param(
    [string]$SourceRoot = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [Parameter(Mandatory)][string]$ParserRoot,
    [string]$OutputRoot = '',
    [ValidateRange(1000, 30000)][int]$ChildTimeoutMs = 30000,
    [ValidateSet('remove-order', 'interleaved', 'ops')][string]$Mode = 'remove-order'
)
# #848/#860: real product member spans + GoopWire; only native/catalog/transport boundaries are fixtures.
# Inputs are read in place. No frozen-copy, hash, input-fence or legacy receipt helpers.
# Default --remove-order stays unchanged. --interleaved-remove diagnoses newer terrain lost to older replay.
# The ops mode runs the original GoopOperationTests; diagnostic failures are not expected passes.
# Run this script with PowerShell 7 -NoProfile; bound the outer invocation to 120 seconds.
# Exit: 0 passed, 1 failed assertions, 2 blocked (compile/launch/timeout/missing result/cleanup).
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$SourceRoot = [IO.Path]::GetFullPath($SourceRoot)
$ParserRoot = [IO.Path]::GetFullPath($ParserRoot)
$fixture = Join-Path $PSScriptRoot 'GoopOperationTests.cs'
$interleavedFixture = Join-Path $PSScriptRoot 'GoopInterleavedRemoveTests.cs'
$fixtureList = @($fixture, $interleavedFixture)
$issue = if ($Mode -eq 'interleaved') { 860 } elseif ($Mode -eq 'ops') { 9 } else { 848 }
$summaryLabel = if ($Mode -eq 'interleaved') { 'GOOP_INTERLEAVED_REMOVE' } elseif ($Mode -eq 'ops') {
    'GOOP_OPS'
} else { 'GOOP_REMOVE_ORDER' }
$entrypoint = if ($Mode -eq 'interleaved') { '--interleaved-remove' } else { "--$Mode" }
$summaryPattern = '^' + [regex]::Escape($summaryLabel) + ' checks=\d+ failures=\d+ nativeUnityExecution=false$'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$sourceFiles = @('EtgMultiplayerGoop.cs', 'EtgMultiplayerGoopBaseline.cs',
    'EtgMultiplayerGoopNativeAdapter.cs', 'EtgMultiplayerGoopWire.cs', 'EtgMultiplayerProtocol.cs',
    'EtgMultiplayerRecoveryReadiness.cs', 'EtgMultiplayerReliableStream.cs')
$sourceList = @($sourceFiles | ForEach-Object { Join-Path $SourceRoot $_ })
$members = [ordered]@{
    'EtgMultiplayerGoop.cs' = @('GoopOp', 'GoopRecord', 'GoopRecordCell', 'GoopAppend', 'TickGoop',
        'BuildGoopOps', 'RemainingTicks', 'HandleGoopOps', 'ApplyGoopOp', 'GoopAgeReplayedOp',
        'IsGoopOpApplied', 'MarkGoopOpApplied', 'SettleGoopOp', 'GoopRepairSettled',
        'NoteGoopUnresolved', 'MinGoopUnresolved', 'RequestGoopReplay', 'RequestGoopBaseline', 'GoopCut',
        'hasAppliedGoopSequence', 'goopSnapshotRequired', 'GoopJournalCapacity',
        'GoopLiveDatagramsPerFrame', 'GoopJournalPruneSlack', 'GoopUnresolvedCapacity',
        'GoopReplayAgeFloorSeconds', 'GoopBaselineProactiveSeconds')
    'EtgMultiplayerGoopBaseline.cs' = @('clientGoopBaselinePhase', 'GoopBaselinePhaseIdle',
        'GoopBaselinePhaseAwaitingParts', 'GoopBaselinePhaseAwaitingEnd',
        'GoopBaselinePhaseInstalling', 'GoopBaselinePhaseCommitting')
    'EtgMultiplayerGoopNativeAdapter.cs' = @('GoopNativeLens', 'goopLens', 'GoopNativeCells',
        'GoopNativeCellState', 'GoopReplayCellAdd', 'GoopReplayCellRemove', 'GoopReplayCellIgnite',
        'GoopReplayCellForceClear')
}
if (Test-Path -LiteralPath (Join-Path $SourceRoot 'EtgMultiplayerGoopCausality.cs')) {
    $members['EtgMultiplayerGoopCausality.cs'] = @('goopApplyingOpId', 'goopApplyingCreation')
}
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
if (!$OutputRoot) {
    $outputPrefix = if ($Mode -eq 'interleaved') { 'goop-interleaved-860-' } else { 'goop-remove-848-' }
    $OutputRoot = Join-Path $tempRoot ($outputPrefix + [guid]::NewGuid().ToString('N'))
}
$OutputRoot = [IO.Path]::GetFullPath($OutputRoot).TrimEnd('\', '/')
if (!$OutputRoot.StartsWith($tempRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OutputRoot must be a fresh directory under TEMP.'
}
if (Test-Path -LiteralPath $OutputRoot) { throw "OutputRoot already exists: $OutputRoot" }
$parent = Split-Path $OutputRoot -Parent
if (!(Test-Path -LiteralPath $parent -PathType Container)) { throw "Output parent missing: $parent" }
for ($entry = Get-Item -LiteralPath $parent; $entry; $entry = $entry.Parent) {
    if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Output ancestor is a reparse point: $($entry.FullName)" }
}
New-Item -ItemType Directory -Path $OutputRoot | Out-Null
$owner = (Get-Acl -LiteralPath $OutputRoot).Owner
$generated = Join-Path $OutputRoot 'ProductMembers.cs'
$exe = Join-Path $OutputRoot 'GoopRemoveOrder.exe'
$generatedFiles = @($generated, $exe)
$children = [Collections.Generic.List[object]]::new()
$spans = [Collections.Generic.List[object]]::new()
$commands = [Collections.Generic.List[object]]::new()
$status = 'blocked'; $reason = ''; $cleanup = 'not-started'
$baseline = $null; $checks = $null; $failures = $null
$startedUtc = [DateTime]::UtcNow.ToString('o')
Write-Output ("GOOP_REMOVE_OUTPUT " + $OutputRoot)
Write-Output 'Native boundary model has no causal Harmony hooks; interleaved mode cannot qualify the causal fix. Use r8-transport-goop-remove-lifetime.ps1 -NativeGeometry for that scope.'

function Invoke-Child([string]$Name, [string]$Image, [string[]]$Arguments) {
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $Image
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $info
    $record = [ordered]@{ name = $Name; image = $Image; arguments = $Arguments;
        pid = $null; startedUtc = $null; exitCode = $null; timedOut = $false; terminal = $false; error = $null }
    $commands.Add(@($Image) + $Arguments)
    $children.Add([pscustomobject]@{ process = $process; record = $record })
    $stdout = ''; $stderr = ''
    try {
        if (!$process.Start()) { throw "Cannot start $Name" }
        $record.pid = $process.Id
        $record.startedUtc = $process.StartTime.ToUniversalTime().ToString('o')
        $outTask = $process.StandardOutput.ReadToEndAsync()
        $errTask = $process.StandardError.ReadToEndAsync()
        if (!$process.WaitForExit($ChildTimeoutMs)) {
            $record.timedOut = $true
            $process.Kill($true)
            $record.terminal = $process.WaitForExit(5000)
        } else { $record.terminal = $true }
        if ($record.terminal) {
            $record.exitCode = $process.ExitCode
            if (!$outTask.Wait(5000) -or !$errTask.Wait(5000)) { throw "Output drain incomplete: $Name" }
            $stdout = $outTask.Result; $stderr = $errTask.Result
        } else { throw "Child still active: $Name" }
    } catch { $record.error = $_.Exception.Message }
    finally {
        [IO.File]::WriteAllText((Join-Path $OutputRoot ($Name + '.stdout.log')), $stdout)
        [IO.File]::WriteAllText((Join-Path $OutputRoot ($Name + '.stderr.log')), $stderr)
    }
    return [pscustomobject]@{ record = $record; stdout = $stdout; stderr = $stderr }
}

try {
    $repository = Split-Path $SourceRoot -Parent
    $baseline = ((& git -C $repository rev-parse HEAD) -join '').Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read source baseline commit.' }
    foreach ($path in $sourceList + $fixtureList + @($compiler,
        (Join-Path $ParserRoot 'Microsoft.CodeAnalysis.dll'),
        (Join-Path $ParserRoot 'Microsoft.CodeAnalysis.CSharp.dll'))) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing input: $path" }
    }
    Add-Type -Path (Join-Path $ParserRoot 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $ParserRoot 'Microsoft.CodeAnalysis.CSharp.dll')
    $goopText = [IO.File]::ReadAllText((Join-Path $SourceRoot 'EtgMultiplayerGoop.cs'))
    $receiveQueue = $goopText.Contains('private void DrainReceivedGoopOps()')
    $symbols = 'GOOP_REMOVE_ORDER'
    if ($receiveQueue) {
        $members['EtgMultiplayerGoop.cs'] += 'DrainReceivedGoopOps', 'pendingGoopOps', 'receivedGoopOps', 'GoopReceiveOpsPerFrame'
        if ($goopText.Contains('struct PendingGoopOp')) {
            $members['EtgMultiplayerGoop.cs'] += 'PendingGoopOp'
        }
    } else { $symbols += ',GOOP_IMMEDIATE_RECEIVE' }
    $typed = [IO.File]::ReadAllText((Join-Path $SourceRoot 'EtgMultiplayerGoopNativeAdapter.cs')).Contains('goopNativeAdapterReady')
    if ($typed) {
        $adapter = 'EtgMultiplayerGoopNativeAdapter.cs'
        $members[$adapter] = @($members[$adapter] | Where-Object { $_ -notin 'GoopNativeLens','goopLens' }) +
            @('goopNativeAdapterReady','GoopNativeCellExists')
        $typedFixture = Join-Path $OutputRoot 'TypedOperationBoundary.cs'
        $boundary = [IO.File]::ReadAllText($fixture)
        $boundary = [regex]::Replace($boundary, '(?ms)goopLens = new GoopNativeLens\s*\{.*?^\s*\};', 'goopNativeAdapterReady = true;')
        $boundary = $boundary.Replace('goopLens.supported', 'goopNativeAdapterReady')
        if (!$boundary.Contains('m_goopedCells')) {
            $boundary = $boundary.Replace('CellData', 'GoopPositionData').Replace('bool onFire;', 'bool IsOnFire;').Replace('.onFire', '.IsOnFire')
            $boundary = $boundary.Replace('public bool Exists, ThrowNext;', 'internal Dictionary<IntVector2, GoopPositionData> m_goopedCells { get { return Cells; } } public bool Exists, ThrowNext;')
        }
        [IO.File]::WriteAllText($typedFixture, $boundary)
        $fixtureList = @($typedFixture, $interleavedFixture)
        $generatedFiles += $typedFixture
    }
    $declarations = [Collections.Generic.List[string]]::new()
    foreach ($file in $members.Keys) {
        $path = Join-Path $SourceRoot $file
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
        $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
        if ($errors.Count) { throw "Syntax errors in $path`: $($errors -join '; ')" }
        $root = $tree.GetRoot()
        $seen = [Collections.Generic.HashSet[int]]::new()
        foreach ($name in $members[$file]) {
            $nodes = @($root.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
                (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                        $_.Declaration.Variables.Identifier.ValueText -ccontains $name)) -and
                $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
            })
            if ($nodes.Count -ne 1) { throw "Expected one product member: $file $name; found $($nodes.Count)" }
            $node = $nodes[0]
            if (!$seen.Add($node.FullSpan.Start)) { continue }
            $declarations.Add($node.ToFullString())
            $spans.Add([ordered]@{ source = $path; member = $name;
                firstLine = $tree.GetLineSpan($node.Span).StartLinePosition.Line + 1;
                start = $node.FullSpan.Start; length = $node.FullSpan.Length })
        }
    }
    $text = "using System;`nusing System.Collections.Generic;`nusing System.Reflection;`nusing System.Text;`nusing UnityEngine;`n" +
        "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($declarations -join "`n") + "`n} }`n"
    [IO.File]::WriteAllText($generated, $text, [Text.UTF8Encoding]::new($false))
    $arguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
        "-define:$symbols", '-optimize+', '-target:exe', "-out:$exe",
        "-r:$framework/System.dll", "-r:$framework/System.Core.dll") +
        @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerRecoveryReadiness.cs',
            'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerGoopWire.cs' | ForEach-Object { Join-Path $SourceRoot $_ }) +
        @($generated) + $fixtureList
    $compile = Invoke-Child 'compile' $compiler $arguments
    if ($compile.record.error -or $compile.record.timedOut -or $compile.record.exitCode -ne 0) {
        throw "Compilation did not pass: exit=$($compile.record.exitCode) timeout=$($compile.record.timedOut) error=$($compile.record.error)"
    }
    $run = Invoke-Child 'run' $exe @($entrypoint)
    if ($run.record.error -or $run.record.timedOut -or !$run.record.terminal) {
        throw "Fixture did not complete: $($run.record.error) timeout=$($run.record.timedOut)"
    }
    $summaries = @($run.stdout -split "`r?`n" | Where-Object {
        $_ -match $summaryPattern
    })
    if ($summaries.Count -ne 1) { throw 'Missing or ambiguous fixture summary.' }
    $match = [regex]::Match($summaries[0], 'checks=(\d+) failures=(\d+)')
    $checks = [int]$match.Groups[1].Value; $failures = [int]$match.Groups[2].Value
    if ($checks -le 0) { throw 'Fixture ran no assertions.' }
    if ($failures -eq 0 -and $run.record.exitCode -eq 0) { $status = 'passed' }
    elseif ($failures -gt 0 -and $run.record.exitCode -eq 1) { $status = 'failed' }
    else { throw "Fixture exit disagrees with summary: $($run.record.exitCode)" }
} catch {
    $reason = $_.Exception.Message
    [IO.File]::WriteAllText((Join-Path $OutputRoot 'failure.log'), ($_ | Out-String))
    $status = 'blocked'
} finally {
    try {
        # Delete only the two files generated by this invocation. Keep raw stdout/stderr and result.
        for ($entry = Get-Item -LiteralPath $OutputRoot; $entry; $entry = $entry.Parent) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Cleanup blocked by reparse point: $($entry.FullName)" }
        }
        if ((Get-Acl -LiteralPath $OutputRoot).Owner -ne $owner) { throw 'Cleanup blocked by changed output owner.' }
        foreach ($child in $children) {
            if ($null -ne $child.record.pid -and !$child.process.HasExited) {
                throw "Cleanup blocked by active owned child: $($child.record.pid)"
            }
        }
        foreach ($path in $generatedFiles) {
            if (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path
                if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Cleanup blocked by generated-file reparse point: $path" }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Cleanup blocked by generated-file owner: $path" }
                Remove-Item -LiteralPath $path -Force -Confirm:$false
            }
        }
        $cleanup = 'generated C#/exe removed; raw logs and result retained'
    } catch {
        $cleanup = $_.Exception.Message
        $status = 'blocked'
        $reason = ($reason + '; ' + $cleanup).Trim(';', ' ')
    }
    $result = [ordered]@{ issue = $issue; mode = $Mode; status = $status; reason = $reason; baseline = $baseline;
        sourceRoot = $SourceRoot; sourceList = $sourceList; fixture = $fixture; fixtures = $fixtureList; runner = $PSCommandPath;
        parserRoot = $ParserRoot; compiler = $compiler; members = @($spans);
        commands = @($commands); children = @($children | ForEach-Object { $_.record });
        checks = $checks; failures = $failures; childTimeoutMs = $ChildTimeoutMs;
        startedUtc = $startedUtc; finishedUtc = [DateTime]::UtcNow.ToString('o');
        nativeUnityExecution = $false; shippingIlVerified = $false; pixelsVerified = $false;
        legacyAssertions = if ($Mode -eq 'ops') { 'run' } else { 'not-run in this mode' };
        outputRoot = $OutputRoot; cleanup = $cleanup }
    [IO.File]::WriteAllText((Join-Path $OutputRoot 'result.json'), ($result | ConvertTo-Json -Depth 12))
    foreach ($child in $children) { $child.process.Dispose() }
}
Write-Output ("$summaryLabel status=$status checks=$checks failures=$failures result=" + (Join-Path $OutputRoot 'result.json'))
if ($status -eq 'passed') { exit 0 }
if ($status -eq 'failed') { exit 1 }
exit 2
