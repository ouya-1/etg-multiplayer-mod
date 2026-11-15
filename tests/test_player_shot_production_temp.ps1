param(
    [string]$BaselineRevision = '56237532',
    [string]$Out = '',
    [string]$GameDirectory = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon',
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60,
    [switch]$Admission
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$issue = if ($Admission) { 1051 } else { 988 }
if ($Admission -and -not $PSBoundParameters.ContainsKey('BaselineRevision')) { $BaselineRevision = 'cc9011c7' }
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not $Out) { $Out = Join-Path $tempRoot ("etgm-shotproduction-$issue-" + [Guid]::NewGuid().ToString('N')) }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ne $tempRoot) { throw 'Output must be a direct TEMP child.' }
if (Test-Path -LiteralPath $Out) { throw "Output already exists: $Out" }
$ancestor = Get-Item -LiteralPath $tempRoot
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'TEMP has a reparse ancestor.' }
    $ancestor = $ancestor.Parent
}
Write-Output "SHOT$issue output=$Out; retain execution logs and result, remove generated sources and binaries."
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).Owner
$generated = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    issue = $issue; status = 'blocked'; project = $project; baselineRevision = $BaselineRevision
    baselineCommit = $null; candidateHead = $null; output = $Out; commands = @(); suites = @()
    boundary = 'Complete product files; Unity, game resources, connection admission and transport are fixtures. Harmony patches CLR fixture methods only. No native game, Unity or Steam validation.'
    cleanup = 'not-started'
}
if ($Admission) {
    $result.boundary = 'Complete shot producer/receiver and protocol files, verbatim Hello/assignment/binding/DropConnection/DiscardConnectionWork and packet/slot methods; Unity/resources, Peer DTO, content/Steam checks, unrelated cleanup and physical transport are fixtures. No native or network validation.'
}
$exitCode = 1
function Invoke-Recorded([string]$Name, [string]$Program, [string[]]$Arguments, [string]$OutputFile = '') {
    if (-not $OutputFile) { $OutputFile = Join-Path $Out "$Name.stdout.log" }
    $errorFile = Join-Path $Out "$Name.stderr.log"
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Program
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $start.WorkingDirectory = $project
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    $start.Environment['ETGM_PLAYER_SHOT_MODEL_LEGACY'] = '0'
    $start.Environment['ETGM_SOURCE_CLOCK_LEGACY'] = '0'
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        if (-not $process.Start()) { throw "$Name did not start." }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $timedOut = -not $process.WaitForExit($TimeoutSeconds * 1000)
        if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
        $commandExit = $process.ExitCode
        [IO.File]::WriteAllText($OutputFile, $stdout.GetAwaiter().GetResult())
        [IO.File]::WriteAllText($errorFile, $stderr.GetAwaiter().GetResult())
    } finally {
        $process.Dispose()
    }
    $record = [pscustomobject]@{
        name = $Name; program = $Program; arguments = $Arguments; exitCode = $commandExit
        timedOut = $timedOut; stdout = $OutputFile; stderr = $errorFile
    }
    $result.commands += $record
    Write-Host "$Name exit=$commandExit timedOut=$timedOut"
    if ($timedOut) { throw "$Name timed out; not behavior evidence." }
    return $record
}
try {
    $git = (Get-Command git -CommandType Application).Source
    $revision = Invoke-Recorded 'baseline-revision' $git @('rev-parse', '--verify', "${BaselineRevision}^{commit}")
    if ($revision.exitCode -ne 0) { throw 'Baseline revision cannot be resolved.' }
    $result.baselineCommit = [IO.File]::ReadAllText($revision.stdout).Trim()
    $head = Invoke-Recorded 'candidate-head' $git @('rev-parse', 'HEAD')
    if ($head.exitCode -ne 0) { throw 'Candidate HEAD cannot be resolved.' }
    $result.candidateHead = [IO.File]::ReadAllText($head.stdout).Trim()
    $names = @(
        'EtgMultiplayerPlayerShots.cs', 'EtgMultiplayerPlayerShotLease.cs', 'EtgMultiplayerPlayerShotProduction.cs',
        'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerAllocA1Pilot.cs', 'EtgMultiplayerProtocol.cs',
        'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerTransportPolicy.cs', 'EtgMultiplayerProjectileMotion.cs'
    )
    $fixtures = @{
        production = @('PlayerShotProductionTests.cs', 'PlayerShotOwnerTransitionTests.cs',
            'PlayerShotWorldChannelTests.cs', 'PlayerShotMotionTests.cs', 'PlayerShotProductionAuditTests.cs')
        model = @('PlayerShotModelTests.cs')
    }
    $requiredFailures = @(
        'audit988-local-ends-batch-keeps-live', 'audit988-relay-ends-batch-by-owner',
        'audit988-terminal-target-retry', 'audit988-terminal-record-limit',
        'audit988-model-three-target-warmups', 'audit988-model-failed-send-retry', 'audit988-model-partial-target-retry'
    )
    $memberNames = @()
    if ($Admission) {
        $names += @('EtgMultiplayerProjectileDescriptor.cs', 'EtgMultiplayerTeamEntryWire.cs')
        $memberNames = @('EtgMultiplayerIdentity.cs', 'EtgMultiplayerSession.cs', 'EtgMultiplayerMod.cs')
        $fixtures.production += 'PlayerShotAdmissionTests.cs'
        $requiredFailureMessages = [ordered]@{
            'admission1051-late-join-fresh-birth' = 'Accepted recipient missed the live shot birth.'
            'admission1051-reconnect-new-binding' = 'Accepted recipient missed the live shot birth.'
            'admission1051-independent-entry-targets' = 'Live entries did not receive independent target receipts.'
            'admission1051-model-none-fresh-birth' = 'No independent accepted-recipient target.'
            'admission1051-model-none-wouldblock-retry' = 'No independent accepted-recipient target.'
            'admission1051-steam-accepted-birth' = 'Accepted recipient missed the live shot birth.'
        }
        $requiredFailures = @($requiredFailureMessages.Keys)
    }
    foreach ($name in $fixtures.production + $fixtures.model) {
        $path = Join-Path $Out $name
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $path
        $generated.Add($path)
    }
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $path = Join-Path $Out $name
        Copy-Item -LiteralPath (Join-Path $GameDirectory "BepInEx/core/$name") -Destination $path
        $generated.Add($path)
    }
    foreach ($control in @('candidate', 'baseline')) {
        foreach ($name in ($names + $memberNames)) {
            $path = Join-Path $Out "$control-$name"
            $generated.Add($path)
            if ($control -eq 'candidate') {
                Copy-Item -LiteralPath (Join-Path $project "src/$name") -Destination $path
            } else {
                $source = Invoke-Recorded "baseline-source-$name" $git @('show', "$($result.baselineCommit):src/$name") $path
                if ($source.exitCode -ne 0) { throw "Baseline source unavailable: $name" }
            }
        }
        if ($Admission) {
            $extracted = Join-Path $Out "$control-AdmissionMembers.cs"
            $generated.Add($extracted)
            & (Join-Path $PSScriptRoot 'extract_player_shot_admission.ps1') -Source $Out -Prefix "$control-" -Out $extracted
        }
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    foreach ($control in @('candidate', 'baseline')) {
        foreach ($suite in @('production', 'model')) {
            $name = "$control-$suite"
            $executable = Join-Path $Out "$name.exe"
            $generated.Add($executable)
            $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
                "/out:$executable", "/reference:$(Join-Path $Out '0Harmony.dll')",
                "/reference:$(Join-Path $framework 'System.dll')", "/reference:$(Join-Path $framework 'System.Core.dll')")
            $arguments += @(foreach ($file in $names) { Join-Path $Out "$control-$file" })
            $arguments += @(foreach ($file in $fixtures[$suite]) { Join-Path $Out $file })
            if ($Admission -and $suite -eq 'production') { $arguments += Join-Path $Out "$control-AdmissionMembers.cs" }
            $compile = Invoke-Recorded "$name-compile" $compiler $arguments
            if ($compile.exitCode -ne 0) { throw "$name compilation failed; not a valid negative control." }
            $test = Invoke-Recorded "$name-test" $executable @()
            $lines = @(Get-Content -LiteralPath $test.stdout)
            $checks = @($lines | Where-Object { $_ -match '^(PASS|FAIL) ' })
            $failures = @($lines | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { ($_ -split ' ')[1] })
            $summaries = @($lines | Where-Object { $_ -match ('^PLAYER-SHOT-' + $suite.ToUpperInvariant() + ' ') })
            $suiteResult = [ordered]@{
                control = $control; suite = $suite; exitCode = $test.exitCode
                checks = $checks.Count; failures = $failures; summary = $summaries
            }
            $result.suites += $suiteResult
            if ($summaries.Count -ne 1 -or $checks.Count -eq 0 -or
                $summaries[0] -notmatch ' checks=(\d+) failures=(\d+) .* protocol=(\d+)$') {
                throw "$name did not finish its complete fixture."
            }
            if ([int]$Matches[1] -ne $checks.Count -or [int]$Matches[2] -ne $failures.Count) {
                throw "$name summary does not match its case results."
            }
            if ($Admission) {
                $expectedChecks = if ($suite -eq 'production') { 159 } else { 16 }
                if ($checks.Count -ne $expectedChecks) {
                    $result.status = 'failed'
                    throw "$name expected $expectedChecks checks, got $($checks.Count)."
                }
            }
            if ($suite -eq 'production' -and $lines -notcontains 'PASS owner-install-fixture-hooks') {
                throw "$name did not execute the existing owner fixture hooks."
            }
            $expectedFailures = @()
            if ($control -eq 'baseline' -and $suite -eq 'production') { $expectedFailures = $requiredFailures }
            $expectedExit = if ($expectedFailures.Count -gt 0) { 1 } else { 0 }
            $missing = @($expectedFailures | Where-Object { $failures -notcontains $_ })
            $unexpected = @($failures | Where-Object { $expectedFailures -notcontains $_ })
            if ($test.exitCode -ne $expectedExit -or $missing.Count -gt 0 -or $unexpected.Count -gt 0 -or
                $failures.Count -ne $expectedFailures.Count) {
                $result.status = 'failed'
                throw "$name unexpected behavior: missing=[$($missing -join ',')] unexpected=[$($unexpected -join ',')] exit=$($test.exitCode)"
            }
            if ($Admission -and $control -eq 'baseline' -and $suite -eq 'production') {
                foreach ($failure in $requiredFailures) {
                    $expectedLine = "FAIL $failure :: InvalidOperationException: $($requiredFailureMessages[$failure])"
                    if ($lines -cnotcontains $expectedLine) {
                        $result.status = 'failed'
                        throw "$name missing exact assertion failure: $expectedLine"
                    }
                }
            }
        }
    }
    $result.status = 'passed-offline-candidate-and-baseline-negative'
    $exitCode = 0
    Write-Output "SHOT$issue candidate fixtures passed; baseline failed exactly the $($requiredFailures.Count) targeted cases with the same fixtures."
} catch {
    $result.error = $_.Exception.Message
    Write-Output "SHOT$issue $($result.status): $($result.error)"
} finally {
    try {
        $ancestor = Get-Item -LiteralPath $Out
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Output has a reparse ancestor.' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $Out).Owner -ne $owner) { throw 'Output owner changed.' }
        $prefix = $Out + '\'
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($prefix, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($consumers.Count -gt 0) { throw 'Output still has active consumers.' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $absolute = (Resolve-Path -LiteralPath $path).Path
            if (-not $absolute.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Generated path escaped output.' }
            $item = Get-Item -LiteralPath $absolute
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Generated path is a reparse point.' }
            if ((Get-Acl -LiteralPath $absolute).Owner -ne $owner) { throw 'Generated path owner changed.' }
            Remove-Item -LiteralPath $absolute -Confirm:$false
        }
        $result.cleanup = 'Removed owned source snapshots, fixture copies, libraries and executables; retained logs and result.json.'
    } catch {
        $exitCode = 1
        $result.status = 'blocked'
        $result.cleanup = "blocked: $($_.Exception.Message)"
        Write-Output "SHOT$issue cleanup $($result.cleanup)"
    }
    [IO.File]::WriteAllText((Join-Path $Out 'result.json'), ($result | ConvertTo-Json -Depth 8))
}
exit $exitCode
