param(
    [string]$SourceRoot = ((Join-Path $PSScriptRoot '../../..')),
    [string]$OriginalRef = '814cd5377dd684dbde3447c7c6bd46d83541f48c',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$CSharp5ParseOnly,
    [string]$RoslynDirectory = ''
)
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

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
$parentDirectory = [IO.Path]::GetDirectoryName($output)
if (-not (Test-Path -LiteralPath $parentDirectory -PathType Container)) { throw 'Output parent must exist' }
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
$fixture = [IO.File]::ReadAllText((Join-Path $root 'etg-test-lab/offline/World/EnvironmentAlivePendingTests.cs'))
$methods = @('MajorDamagePrefix', 'SendEnvironmentRequest', 'BuildEnvironmentRequestPacket',
    'IsTerminalEnvironmentRequest', 'DispatchEnvironmentRequest', 'RefillEnvironmentSendTokens',
    'RegisterEnvironmentRequest', 'TickEnvironmentSends', 'HandleEnvironmentAck',
    'ClearPendingEnvironmentRequestsForObject', 'ClassifyEnvironmentRequest', 'TickEnvironmentRequests',
    'HandleEnvironmentState', 'HandleEnvironmentRequest', 'HostEnvironmentQueueFor',
    'EnvironmentRequestAnswersWithoutWork', 'TickHostEnvironmentRequests', 'ApplyEnvironmentRequest',
    'SendEnvironmentAck', 'MajorDamagePostfix', 'PublishBreakable', 'PublishEnvironmentState',
    'ResetEnvironmentScanBudget', 'EnvironmentReplayAllowed', 'DeferEnvironmentReplay',
    'EnvironmentReplayEpisodeClear', 'ClearPendingEnvironmentReplay')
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
    $record = [ordered]@{ executable = $Executable; arguments = $Arguments; timeoutMs = 30000;
        processId = $process.Id; timedOut = $timedOut; exitCode = $process.ExitCode;
        stdoutLog = $LogPrefix + '.stdout.log'; stderrLog = $LogPrefix + '.stderr.log' }
    $commands.Add($record)
    return [pscustomobject]@{ exitCode = $process.ExitCode; timedOut = $timedOut; stdout = $stdout; stderr = $stderr }
}
function Extract-Unique([string]$Text, [string]$Pattern, [string]$Name) {
    $matches = [regex]::Matches($Text, $Pattern)
    if ($matches.Count -ne 1) { throw "Actual member extraction mismatch: $Name ($($matches.Count))" }
    return $matches[0].Value
}
try {
    if ($CSharp5ParseOnly) {
        if (-not $RoslynDirectory) { throw 'Parse-only mode requires explicit RoslynDirectory' }
        foreach ($assembly in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
            Add-Type -Path (Join-Path $RoslynDirectory ($assembly + '.dll'))
        }
        $parseOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
            [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    }
    foreach ($mode in @('candidate', 'original')) {
        $sources = @{}
        foreach ($name in @('EtgMultiplayerEnvironment.cs', 'EtgMultiplayerCombat.cs',
                'EtgMultiplayerCursePots.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerTransactionLedger.cs')) {
            $sources[$name] = if ($mode -eq 'original') {
                $lines = & git -C $root show ($baseline + ':src/' + $name)
                if ($LASTEXITCODE -ne 0) { throw "Cannot read actual original Git source: $name" }
                $lines -join "`n"
            } else { [IO.File]::ReadAllText((Resolve-EtgmSrc (Join-Path $root 'src') $name)) }
        }
        $source = if ($mode -eq 'original') { $sources['EtgMultiplayerEnvironment.cs'] } else {
            & (Join-Path $root 'tools/extract_product_members.ps1') -Source (Join-Path $root 'src') -Domain Environment
        }
        $parts = [Collections.Generic.List[string]]::new()
        $parts.Add('using System; using System.Collections; using System.Collections.Generic; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
        foreach ($name in $methods) {
            $parts.Add((Extract-Unique $source ('(?ms)^        (?:private|public) [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}') $name))
        }
        foreach ($name in $classes) {
            $parts.Add((Extract-Unique $source ('(?ms)^        private sealed class ' + $name + '\b.*?^        \}') $name))
        }
        $fieldDeclarations = [Collections.Generic.HashSet[string]]::new()
        foreach ($name in $fields) {
            $pattern = '(?m)^        private (?:(?:const|readonly|static)\s+)*[\w.]+(?:<[^;\r\n=]+>)?(?:\[\])?\s+'
            $pattern += '(?:\w+(?:\s*=\s*[^,;\r\n]+)?\s*,\s*)*' + [regex]::Escape($name) + '(?=\s*(?:=|,|;))[^;]*;'
            $declaration = Extract-Unique $source $pattern $name
            if ($fieldDeclarations.Add($declaration)) { $parts.Add($declaration) }
        }
        $parts.Add((Extract-Unique $sources['EtgMultiplayerCombat.cs'] '(?ms)^        private static bool IsFinite\([^)]*\).*?^        \}' 'IsFinite'))
        $parts.Add((Extract-Unique $sources['EtgMultiplayerCursePots.cs'] '(?m)^        private const byte EnvironmentCursePot = [^;]+;' 'EnvironmentCursePot'))
        if ($source.Contains('BigShotgunEnvironmentKind')) {
            $bigShotgun = if ($mode -eq 'original') {
                $lines = & git -C $root show ($baseline + ':src/' + 'EtgMultiplayerBigShotgun.cs')
                if ($LASTEXITCODE -ne 0) { throw 'Cannot read actual original Big Shotgun Git source' }
                $lines -join "`n"
            } else { [IO.File]::ReadAllText((Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerBigShotgun.cs')) }
            $parts.Add((Extract-Unique $bigShotgun '(?m)^        private const byte BigShotgunEnvironmentKind = [^;]+;' 'BigShotgunEnvironmentKind'))
        }
        $revision = [regex]::Matches($sources['EtgMultiplayerProtocol.cs'], '(?m)^        public const byte Revision = (\d+);')
        if ($revision.Count -ne 1) { throw 'Protocol revision extraction mismatch' }
        $parts.Add('private const byte ProtocolRevision = ' + $revision[0].Groups[1].Value + ';')
        $parts.Add('} }')
        $productPath = Join-Path $output ($mode + '-ProductMethods.cs')
        $ledgerPath = Join-Path $output ($mode + '-TransactionLedger.cs')
        $fixturePath = Join-Path $output ($mode + '-EnvironmentAlivePendingTests.cs')
        $executable = Join-Path $output ($mode + '-EnvironmentAlivePendingTests.exe')
        $productText = $parts -join "`n"
        # The original Git product predates the environment-specific concrete type.
        # Bind only this fixture field; keep the actual original ledger and algorithms.
        $modeFixture = if ($mode -eq 'original') {
            $fixture.Replace('EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();',
                'TransactionLedger environmentLedger = new TransactionLedger();')
        } else { $fixture }
        $inputTexts = @($productText, $sources['EtgMultiplayerTransactionLedger.cs'], $modeFixture)
        $inputPaths = @($productPath, $ledgerPath, $fixturePath)
        for ($i = 0; $i -lt $inputPaths.Count; $i++) {
            [IO.File]::WriteAllText($inputPaths[$i], $inputTexts[$i], [Text.UTF8Encoding]::new($false))
            $generated.Add($inputPaths[$i])
        }
        $case = [ordered]@{ mode = $mode; sourceHead = $(if ($mode -eq 'original') { $baseline } else { $head });
            sourceMode = $(if ($mode -eq 'original') { 'ACTUAL_GIT_ORIGINAL' } else { 'CURRENT_WORKTREE_FILES' });
            fixture = Join-Path $root 'etg-test-lab/offline/World/EnvironmentAlivePendingTests.cs'; sameFixtureForBoth = $true;
            compileExit = $null; testExit = $null; result = 'blocked'; failedCases = @() }
        $cases.Add($case)
        if ($CSharp5ParseOnly) {
            $errors = @(foreach ($i in 0..2) {
                $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($inputTexts[$i], $parseOptions)
                foreach ($diagnostic in $tree.GetDiagnostics()) {
                    if ($diagnostic.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Error) {
                        $inputPaths[$i] + ': ' + $diagnostic.ToString()
                    }
                }
            })
            [IO.File]::WriteAllText((Join-Path $output ($mode + '-parse.log')), ($errors -join "`n"), [Text.UTF8Encoding]::new($false))
            $case['parseErrors'] = $errors
            $case['result'] = $(if ($errors.Count -eq 0) { 'passed' } else { 'failed' })
            continue
        }
        $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
        $core = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.Core.dll'
        $system = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.dll'
        $generated.Add($executable)
        $compileArgs = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
            ('-r:' + $system), ('-r:' + $core), ('-out:' + $executable)) + $inputPaths
        if ($mode -eq 'candidate') { $compileArgs += Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerProjectileWire.cs' }
        if ($mode -eq 'original') { $compileArgs += '-define:ENV_ALIVE_ORIGINAL' }
        else { $compileArgs += Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerEnvironmentAttributionCore.cs' }
        $compile = Invoke-OwnedChild $compiler $compileArgs (Join-Path $output ($mode + '-compile'))
        $case['compileExit'] = $compile.exitCode
        if ($compile.timedOut -or $compile.exitCode -ne 0) { $case['result'] = 'failed'; continue }
        $run = Invoke-OwnedChild $executable @() (Join-Path $output ($mode + '-test'))
        $case['testExit'] = $run.exitCode
        $summary = [regex]::Match($run.stdout, 'ENVIRONMENT_ALIVE_PENDING_CLR checks=(\d+) failures=(\d+) native=false')
        $case['failedCases'] = @($run.stdout -split '\r?\n' | Where-Object { $_ -like 'FAIL *' })
        $case['checks'] = $(if ($summary.Success) { [int]$summary.Groups[1].Value } else { $null })
        $case['failures'] = $(if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null })
        $expectedFailure = 'FAIL Alive HP90 preserves unadmitted second transaction'
        $case['expectedFailure'] = $(if ($mode -eq 'original') { $expectedFailure } else { $null })
        $ok = -not $run.timedOut -and $summary.Success -and [int]$summary.Groups[1].Value -gt 0
        if ($mode -eq 'original') {
            $ok = $ok -and $run.exitCode -eq 1 -and [int]$summary.Groups[2].Value -gt 0 -and $case['failedCases'] -contains $expectedFailure
        } else { $ok = $ok -and $run.exitCode -eq 0 -and [int]$summary.Groups[2].Value -eq 0 }
        $case['result'] = $(if ($ok) { 'passed' } else { 'failed' })
    }
    $passed = $cases.Count -eq 2 -and $cases[0]['result'] -eq 'passed' -and $cases[1]['result'] -eq 'passed'
} catch {
    $runnerError = $_.ToString()
} finally {
    try {
        Assert-PlainAncestors $output
        foreach ($child in $children) {
            if (-not $child.HasExited) { throw "Owned child still active: $($child.Id)" }
        }
        $live = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID })
        foreach ($path in $generated) {
            $resolved = [IO.Path]::GetFullPath($path)
            if (-not $resolved.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escapes owned output' }
            if (-not (Test-Path -LiteralPath $resolved)) { continue }
            Assert-PlainAncestors $resolved
            if ((Get-Acl -LiteralPath $resolved).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $owner) { throw "Generated file ownership changed: $resolved" }
            $consumers = @($live | Where-Object {
                $_.ExecutablePath -eq $resolved -or ($_.CommandLine -and $_.CommandLine.IndexOf($resolved, [StringComparison]::OrdinalIgnoreCase) -ge 0)
            })
            if ($consumers.Count -gt 0) { throw "Live consumer references generated input: $resolved" }
            Remove-Item -LiteralPath $resolved -Force -Confirm:$false
            $cleanup.Add($resolved)
        }
    } catch { $cleanupBlocked.Add($_.ToString()) }
    foreach ($child in $children) { $child.Dispose() }
    [ordered]@{
        issue = 874; sourceRoot = $root; sourceHead = $head; originalRef = $baseline;
        mode = $(if ($CSharp5ParseOnly) { 'CSHARP5_PARSE_ONLY' } else { 'SCOPED_CLR_POSITIVE_AND_ACTUAL_GIT_NEGATIVE' });
        result = $(if ($runnerError -or $cleanupBlocked.Count -gt 0) { 'blocked' } elseif ($passed) { 'passed' } else { 'failed' });
        behaviorTests = $(if ($CSharp5ParseOnly) { 'NOT_RUN' } else { 'SEE_CASE_EXIT_CODES' });
        scope = 'ACTUAL_ENV_CAPTURE_SEND_REGISTER_STATE_ACK_RETRY_HOST_ADMISSION_DRAIN_APPLY_PUBLICATION_AND_FULL_LEDGER';
        boundary = 'MODELED_UNITY_HARMONY_NATIVE_MAJOR_RULES_WORLD_LOOKUP_DATAGRAM_DELIVERY_AND_UNRELATED_KIND_ADAPTERS';
        bigShotgun = 'NOT_TESTED; product kind extracted when referenced; request/completion adapters throw if invoked';
        native = $false; deployment = 'NOT_RUN'; window = 'NOT_USED'; raw1Reordering = 'NOT_TESTED_OR_CHANGED';
        extractedMethods = $methods + 'IsFinite'; extractedClasses = $classes; extractedFields = $fields;
        cases = @($cases.ToArray()); commands = @($commands.ToArray()); runnerError = $runnerError;
        cleanupRemoved = @($cleanup.ToArray()); cleanupBlocked = @($cleanupBlocked.ToArray());
        retained = 'RAW_STDOUT_STDERR_PARSE_LOGS_AND_LIGHTWEIGHT_RESULT_ONLY; sources/executables regenerated on next run'
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
}
Write-Output ('ENVIRONMENT_ALIVE_PENDING_RESULT ' + (Join-Path $output 'result.json'))
if ($runnerError -or $cleanupBlocked.Count -gt 0 -or -not $passed) { exit 1 }
