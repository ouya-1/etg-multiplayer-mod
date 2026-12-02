#requires -Version 7.0
# Run with the designated PowerShell 7 executable and -NoProfile. Editor does not execute this runner.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$SourceRoot,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$OriginalRef = '2290e8bddcfea29879f15c6f639bd124348b9bb0',
    [string]$BeforeRef = ''
)
$ErrorActionPreference = 'Stop'
$clock = [Diagnostics.Stopwatch]::StartNew()
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$commands = [Collections.Generic.List[object]]::new()
$variants = [Collections.Generic.List[object]]::new()
$ownedDirectories = [Collections.Generic.List[string]]::new()
$createdOutput = $false
$exitCode = 1
$summary = [ordered]@{
    status = 'blocked'; sourceRoot = $SourceRoot; outputDirectory = $OutputDirectory
    originalRef = $OriginalRef; beforeRef = $BeforeRef; outerBudgetMs = 180000; childBudgetMs = 30000
    commands = $commands; variants = $variants; errors = @()
    cleanup = [ordered]@{ status = 'not-started'; removed = @(); retained = @(); reason = $null }
    limitations = @('Whole actual HeartStorage and Wire compiled; conditional native/Harmony/clock/World/ground boundaries',
        'wholeSession, envelope authorization, native hooks and real Pickup/Currency/World effects NOTRUN',
        'historical and current floor/full/default policies are checked separately; no native execution or deployment')
}

function Invoke-Child {
    param([string]$Label, [string]$Executable, [string[]]$Arguments, [string]$StdoutPath)
    $remaining = 180000 - $clock.ElapsedMilliseconds
    if ($remaining -le 0) { throw 'Outer 180s budget exhausted before child launch.' }
    $limit = [int][Math]::Min(30000, $remaining)
    if (-not $StdoutPath) { $StdoutPath = Join-Path $OutputDirectory ($Label + '.stdout.log') }
    $stderrPath = Join-Path $OutputDirectory ($Label + '.stderr.log')
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.WorkingDirectory = $SourceRoot
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    if (-not $process.Start()) { throw ('Could not launch ' + $Label) }
    $children.Add($process)
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $timedOut = -not $process.WaitForExit($limit)
    if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
    [IO.File]::WriteAllText($StdoutPath, $stdoutTask.GetAwaiter().GetResult(), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($stderrPath, $stderrTask.GetAwaiter().GetResult(), [Text.UTF8Encoding]::new($false))
    $record = [pscustomobject]@{
        label = $Label; executable = $Executable; arguments = $Arguments; timeoutMs = $limit
        exitCode = $process.ExitCode; timedOut = $timedOut; stdout = $StdoutPath; stderr = $stderrPath
    }
    $commands.Add($record)
    return $record
}

try {
    $SourceRoot = [IO.Path]::GetFullPath($SourceRoot)
    $OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
    $summary.sourceRoot = $SourceRoot
    $summary.outputDirectory = $OutputDirectory
    if (-not [IO.Directory]::Exists($SourceRoot)) { throw 'SourceRoot must be an existing candidate directory.' }
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
    $outputParent = [IO.Path]::GetDirectoryName($OutputDirectory).TrimEnd('\', '/')
    $name = [IO.Path]::GetFileName($OutputDirectory)
    if (-not $outputParent.Equals($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
        -not $name.StartsWith('etgm-heart887-', [StringComparison]::Ordinal) -or
        $name.Length -le 'etgm-heart887-'.Length) {
        throw 'OutputDirectory must be a fresh direct TEMP child named etgm-heart887-*.'
    }
    # Verify the output parent and every ancestor before creating the exclusively owned directory.
    $ancestor = Get-Item -LiteralPath $outputParent
    while ($null -ne $ancestor) {
        if (($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw ('Reparse output ancestor is not allowed: ' + $ancestor.FullName)
        }
        $ancestor = $ancestor.Parent
    }
    if (Test-Path -LiteralPath $OutputDirectory) { throw 'OutputDirectory already exists; no reuse or cleanup of others.' }
    $runSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    if ([string]::IsNullOrWhiteSpace($runSid)) { throw 'Current invocation SID is unknown.' }
    $summary.cleanup.ownerSid = $runSid
    [void][IO.Directory]::CreateDirectory($OutputDirectory)
    $createdOutput = $true
    $fixture = Join-Path $SourceRoot 'tests\HeartStorageTransactionTests.cs'
    $productRelative = @('src/EtgMultiplayerHeartStorage.cs', 'src/EtgMultiplayerHeartStorageWire.cs')
    if (-not [IO.File]::Exists($fixture)) { throw 'Candidate fixture is missing.' }
    foreach ($relative in $productRelative) {
        if (-not [IO.File]::Exists((Join-Path $SourceRoot $relative))) { throw ('Candidate source missing: ' + $relative) }
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
    $csc = Join-Path $framework 'csc.exe'
    if (-not [IO.File]::Exists($csc)) { throw 'C# 5 framework compiler is unavailable.' }
    $variantLabels = @('current', 'original')
    if ($BeforeRef) { $variantLabels += 'before' }
    foreach ($label in $variantLabels) {
        $inputDirectory = Join-Path $OutputDirectory ($label + '-generated')
        [void][IO.Directory]::CreateDirectory($inputDirectory)
        $ownedDirectories.Add($inputDirectory)
        $sources = [Collections.Generic.List[string]]::new()
        foreach ($relative in $productRelative) {
            $destination = Join-Path $inputDirectory ([IO.Path]::GetFileName($relative))
            if ($label -eq 'current') {
                [IO.File]::Copy((Join-Path $SourceRoot $relative), $destination)
            } else {
                # Export actual Git source. Export stdout is the disposable source, not a duplicate retained log.
                $reference = if ($label -eq 'before') { $BeforeRef } else { $OriginalRef }
                $export = Invoke-Child -Label ($label + '-export-' + [IO.Path]::GetFileNameWithoutExtension($relative)) `
                    -Executable 'git' -Arguments @('-C', $SourceRoot, 'show', ($reference + ':' + $relative)) -StdoutPath $destination
                if ($export.timedOut -or $export.exitCode -ne 0) { throw ('Actual original source export failed: ' + $relative) }
            }
            $sources.Add($destination)
        }
        $fixtureCopy = Join-Path $inputDirectory 'HeartStorageTransactionTests.cs'
        [IO.File]::Copy($fixture, $fixtureCopy)
        $sources.Add($fixtureCopy)
        $exe = Join-Path $inputDirectory 'HeartStorageTransactionTests.exe'
        $compileArguments = @('/noconfig', '/nologo', '/langversion:5', '/target:exe', '/debug-', '/optimize+',
            ('/reference:' + (Join-Path $framework 'System.dll')),
            ('/reference:' + (Join-Path $framework 'System.Core.dll')), ('/out:' + $exe))
        if ($label -eq 'original') { $compileArguments += '/define:ORIGINAL_HEART_STORAGE' }
        if ([IO.File]::ReadAllText($sources[0]).Contains('heartLocalHalfHearts')) {
            $compileArguments += '/define:HEART_STORAGE_DEPOSIT_AUTHORITY'
        }
        if ([IO.File]::ReadAllText($sources[0]).Contains('private void ResetHeartStorageFloor()')) {
            $compileArguments += '/define:SCOPED_HEART_STORAGE'
        }
        $compileArguments += $sources.ToArray()
        $entry = [ordered]@{ label = $label; compile = $null; run = $null; rawResult = $null; result = $null; status = 'blocked' }
        $variants.Add($entry)
        $compile = Invoke-Child -Label ($label + '-compile') -Executable $csc -Arguments $compileArguments
        $entry.compile = $compile
        if ($compile.timedOut -or $compile.exitCode -ne 0) {
            $entry.status = 'compile-failed'
            continue # Still compile the other variant; a compile failure is never an expected negative pass.
        }
        $rawResult = Join-Path $OutputDirectory ($label + '.rawresult.json')
        $run = Invoke-Child -Label ($label + '-run') -Executable $exe -Arguments @($rawResult)
        $entry.run = $run
        $entry.rawResult = $rawResult
        if ($run.timedOut -or -not [IO.File]::Exists($rawResult)) {
            $entry.status = 'run-blocked'
            continue
        }
        $entry.result = [IO.File]::ReadAllText($rawResult) | ConvertFrom-Json
        $entry.status = 'executed'
    }

    $current = $variants | Where-Object { $_.label -eq 'current' } | Select-Object -First 1
    $original = $variants | Where-Object { $_.label -eq 'original' } | Select-Object -First 1
    $expectedTargets = @(
        'TARGET.shared-heart.different-slots-only-one-deposit',
        'TARGET.shared-heart.same-slot-different-transactions-only-one-deposit',
        'TARGET.shared-heart.unmapped-network-request-not-sent',
        'TARGET.cross-slot.retry-recovers-own-pending-and-mirror',
        'TARGET.cross-slot.lower-revision-keeps-global-latest',
        'TARGET.old-ack.cannot-cancel-new-transaction',
        'TARGET.two-pending.only-exact-transaction-removed',
        'TARGET.stale.exact-ack-still-confirms',
        'TARGET.full.is-not-transaction-ack',
        'TARGET.refused-full.exact-ack-confirms'
    )
    $summary.expectedOriginalTargetFailures = $expectedTargets
    $currentPassed = $null -ne $current -and $current.status -eq 'executed' -and $current.compile.exitCode -eq 0 `
        -and $current.run.exitCode -eq 0 -and $current.result.schema -eq 18 -and $current.result.actualChecks -gt 0 `
        -and @($current.result.failures).Count -eq 0
    $originalContract = $null -ne $original -and $original.status -eq 'executed' -and $original.compile.exitCode -eq 0 `
        -and $original.run.exitCode -eq 1 -and $original.result.schema -eq 14 -and $original.result.actualChecks -gt 0
    if ($originalContract) {
        $actualFailures = @($original.result.failures | Sort-Object)
        $expectedFailures = @($expectedTargets | Sort-Object)
        $originalContract = $actualFailures.Count -eq $expectedFailures.Count `
            -and @((Compare-Object $expectedFailures $actualFailures)).Count -eq 0
    }
    $sameCoreChecks = $false
    if ($null -ne $current.result -and $null -ne $original.result) {
        $lifecyclePolicyChecks = @('full.existing-stale-full-rollback-preserved', 'gate.default-is-false',
            'floor.client-clear-keeps-state-and-global', 'floor.host-clear-full20', 'floor.tracking-first-not-transition',
            'floor.tracking-clears-original-pending-and-txn', 'policy.stale-full-preserves-newer-slot',
            'policy.default-enabled', 'policy.native-floor-clear-is-not-namespace-change',
            'policy.floor-reset-clears-debt-watermarks-and-mirror', 'policy.host-floor-full-restores-new-namespace',
            'shared-heart.native-delta-uses-zero-id', 'shared-heart.native-delta-zero-id-preserved',
            'shared-heart.native-delta-uses-local-credit', 'shared-heart.zero-id-cannot-credit-host')
        $currentCore = @($current.result.checks | Where-Object { $_.name -notlike 'watermarks.*' -and $_.name -cnotin $lifecyclePolicyChecks } |
            ForEach-Object { $_.name } | Sort-Object)
        $originalCore = @($original.result.checks | Where-Object { $_.name -cnotin $lifecyclePolicyChecks } |
            ForEach-Object { $_.name } | Sort-Object)
        $sameCoreChecks = $currentCore.Count -gt 0 -and $currentCore.Count -eq $originalCore.Count `
            -and @((Compare-Object $currentCore $originalCore)).Count -eq 0
        # Also require every declared negative target to be an executed failed check, not only a string in failures.
        foreach ($target in $expectedTargets) {
            $observed = @($original.result.checks | Where-Object { $_.name -eq $target -and $_.passed -eq $false })
            $originalContract = $originalContract -and $observed.Count -eq 1
        }
    }
    $summary.currentPassed = $currentPassed
    $summary.originalExactTargetContract = $originalContract
    $summary.sameExecutedCoreChecks = $sameCoreChecks
    $beforeContract = $true
    if ($BeforeRef) {
        $before = $variants | Where-Object { $_.label -eq 'before' } | Select-Object -First 1
        $expectedBefore = @($expectedTargets | Where-Object { $_ -like 'TARGET.shared-heart.*' } | Sort-Object)
        $beforeContract = $null -ne $before -and $before.status -eq 'executed' -and $before.compile.exitCode -eq 0 `
            -and $before.run.exitCode -eq 1 -and $before.result.schema -eq 18 -and $before.result.actualChecks -gt 0
        if ($beforeContract) {
            $beforeFailures = @($before.result.failures | Sort-Object)
            $beforeChecks = @($before.result.checks | ForEach-Object { $_.name } | Sort-Object)
            $currentChecks = @($current.result.checks | ForEach-Object { $_.name } | Sort-Object)
            $beforeContract = $expectedBefore.Count -eq 3 -and $beforeFailures.Count -eq $expectedBefore.Count `
                -and @((Compare-Object $expectedBefore $beforeFailures)).Count -eq 0 `
                -and $beforeChecks.Count -eq $currentChecks.Count `
                -and @((Compare-Object $currentChecks $beforeChecks)).Count -eq 0
            foreach ($target in $expectedBefore) {
                $beforeContract = $beforeContract -and @($before.result.checks |
                    Where-Object { $_.name -eq $target -and $_.passed -eq $false }).Count -eq 1
            }
        }
        $summary.beforeExactTargetContract = $beforeContract
    }
    if ($currentPassed -and $originalContract -and $sameCoreChecks -and $beforeContract) { $summary.status = 'passed'; $exitCode = 0 }
    else { $summary.status = 'failed' }
} catch {
    $summary.errors = @($_.Exception.ToString())
    $summary.status = 'blocked'
} finally {
    if ($createdOutput) {
        # Only generated copies/executables owned by this invocation are retired. Keep raw compile/run
        # stdout/stderr, raw result JSON and summary; never touch SourceRoot, ParserRoot, local or native files.
        try {
            foreach ($child in $children) {
                if (-not $child.HasExited) { throw ('Owned child still active: ' + $child.Id) }
            }
            $parentNow = Get-Item -LiteralPath $outputParent
            while ($null -ne $parentNow) {
                if (($parentNow.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                    throw ('Output ancestor changed to reparse: ' + $parentNow.FullName)
                }
                $parentNow = $parentNow.Parent
            }
            $outputNow = Get-Item -LiteralPath $OutputDirectory
            if (($outputNow.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Output directory became a reparse point.' }
            $outputOwner = (Get-Acl -LiteralPath $OutputDirectory -ErrorAction Stop).GetOwner([Security.Principal.SecurityIdentifier]).Value
            if ($outputOwner -ne $runSid) { throw ('Output directory SID owner mismatch: ' + $OutputDirectory) }
            foreach ($directory in $ownedDirectories) {
                if (-not [IO.Path]::GetDirectoryName($directory).Equals($OutputDirectory, [StringComparison]::OrdinalIgnoreCase)) {
                    throw 'Generated directory ownership/path mismatch.'
                }
                $item = Get-Item -LiteralPath $directory
                if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw ('Generated reparse point: ' + $directory) }
                $directoryOwner = (Get-Acl -LiteralPath $directory -ErrorAction Stop).GetOwner([Security.Principal.SecurityIdentifier]).Value
                if ($directoryOwner -ne $runSid) { throw ('Generated directory SID owner mismatch: ' + $directory) }
            }
            # Check every output descendant, including retained evidence, before retiring generated inputs.
            foreach ($descendant in Get-ChildItem -LiteralPath $OutputDirectory -Recurse -Force -ErrorAction Stop) {
                if (($descendant.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                    throw ('Output descendant reparse point: ' + $descendant.FullName)
                }
                $descendantOwner = (Get-Acl -LiteralPath $descendant.FullName -ErrorAction Stop).GetOwner([Security.Principal.SecurityIdentifier]).Value
                if ($descendantOwner -ne $runSid) { throw ('Output descendant SID owner mismatch: ' + $descendant.FullName) }
            }
            # Child termination alone does not establish absence of other consumers. Unknown process
            # metadata or an active executable/command-line reference blocks all generated deletion.
            $activeProcesses = @(Get-CimInstance -ClassName Win32_Process -Property ProcessId, ExecutablePath, CommandLine -ErrorAction Stop)
            if ($activeProcesses.Count -eq 0) { throw 'Active process consumer inventory is unknown.' }
            foreach ($activeProcess in $activeProcesses) {
                if ($activeProcess.ProcessId -eq $PID) { continue }
                # Kernel pseudo-processes PID0/4 have no user executable or command line.
                if (($activeProcess.ProcessId -eq 0 -or $activeProcess.ProcessId -eq 4) -and
                    [string]::IsNullOrWhiteSpace($activeProcess.ExecutablePath) -and
                    [string]::IsNullOrWhiteSpace($activeProcess.CommandLine)) { continue }
                if ([string]::IsNullOrWhiteSpace($activeProcess.ExecutablePath) -or
                    [string]::IsNullOrWhiteSpace($activeProcess.CommandLine)) {
                    throw ('Active process consumer metadata is unknown: PID ' + $activeProcess.ProcessId)
                }
                $executablePath = $activeProcess.ExecutablePath.Replace('/', '\')
                $commandLine = $activeProcess.CommandLine.Replace('/', '\')
                if ($executablePath.IndexOf($OutputDirectory, [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
                    $commandLine.IndexOf($OutputDirectory, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                    throw ('Active output consumer: PID ' + $activeProcess.ProcessId)
                }
            }
            foreach ($directory in $ownedDirectories) {
                Remove-Item -LiteralPath $directory -Recurse -Force -Confirm:$false
                $summary.cleanup.removed += $directory
            }
            $summary.cleanup.status = 'completed'
            $summary.cleanup.retained = @('compile/run stdout and stderr', 'original Git export stderr', 'rawresult JSON', 'result.json')
        } catch {
            $summary.cleanup.status = 'blocked'
            $summary.cleanup.reason = $_.Exception.ToString()
            $summary.status = 'blocked'
            $exitCode = 1
        }
        $summary.elapsedMs = $clock.ElapsedMilliseconds
        [IO.File]::WriteAllText((Join-Path $OutputDirectory 'result.json'), ($summary | ConvertTo-Json -Depth 15), [Text.UTF8Encoding]::new($false))
    }
    foreach ($child in $children) { $child.Dispose() }
    Write-Output ($summary | ConvertTo-Json -Depth 15)
}
exit $exitCode
