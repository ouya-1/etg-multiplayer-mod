param(
    [string]$BaselineRevision = '56237532',
    [string]$Out = '',
    [string]$GameDirectory = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon',
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60,
    [switch]$Admission,
    [switch]$Relay,
    [switch]$Recovery,
    [switch]$RecoveryDelta,
    [switch]$CandidateOnly,
    [ValidateSet('None', 'NoRecordFilter')][string]$Mutation = 'None',
    [string]$ProductRoot = (Split-Path -Parent $PSScriptRoot)
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
if ($Admission) { $Relay = $true }
if ($CandidateOnly -and ($Relay -or $Recovery -or $RecoveryDelta -or $Mutation -ne 'None')) {
    throw 'CandidateOnly supports only the default production/model suites; do not combine it with Admission, Relay, Recovery, RecoveryDelta or Mutation.'
}
if ($Recovery -and $Relay) { throw 'Recovery is an independent focused suite; do not combine it with Relay or Admission.' }
if ($RecoveryDelta -and -not $Recovery) { throw 'RecoveryDelta requires Recovery mode.' }
$project = (Resolve-Path -LiteralPath $ProductRoot).Path
$issue = if ($Recovery) { 1077 } elseif ($Relay) { 1069 } else { 988 }
if ($Recovery -and -not $PSBoundParameters.ContainsKey('BaselineRevision')) { $BaselineRevision = '3333de2a' }
$extractAdmission = $Relay -or $Recovery
if ($Relay) {
    if (-not $PSBoundParameters.ContainsKey('BaselineRevision')) { $BaselineRevision = 'a25bc9bf' }
    elseif ($BaselineRevision -like 'cc9011c7*') {
        throw 'Baseline cc9011c7 belongs to the retired Admission159 suite. Use: pwsh -NoProfile -File tests/test_player_shot_production_temp.ps1 -Relay -BaselineRevision a25bc9bf'
    }
}
if ($Mutation -ne 'None' -and -not $Relay) { throw 'Mutation requires Relay mode.' }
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
    cleanup = 'not-started'; mutation = $Mutation; recoveryDelta = [bool]$RecoveryDelta; candidateOnly = [bool]$CandidateOnly
}
if ($CandidateOnly) { $result.baselineRevision = $null }
if ($extractAdmission) {
    $result.boundary = 'Complete shot producer/receiver and protocol files, verbatim Hello/assignment/binding/DropConnection/DiscardConnectionWork and packet/slot methods; Unity/resources, Peer DTO, content/Steam checks, unrelated cleanup and physical transport are fixtures. No native or network validation.'
}
if ($Recovery) {
    $result.boundary += ' Recovery1077 only: verbatim host HandleRecoveryHandshake and packet builder open the gate. Client completion/vitals restoration are unexecuted throwing boundaries; transport-pending and same-tuple recovery transitions are explicit fixture inputs. Normal Capture/End/Tick/Flush drive capacity without table removal. Historical production/relay/model suites are not executed.'
}
if ($Relay) {
    $result.boundary += ' Same-Pump ordering is modeled by consecutive actual relay calls before actual Tick/Flush; the outer Pump/dispatcher is not executed. Terminal pose and End come from actual local capture/End/production, not authored terminal packets. Only the dedicated decoder case explicitly ORs the new bit for the old-decoder negative control. No delivery or one-rendered-frame guarantee.'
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
    $start.Environment['ETGM_ALLOC_A1_LEGACY'] = '0'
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
    $git = (Get-Command git -CommandType Application -TotalCount 1).Source
    if (-not $CandidateOnly) {
        $revision = Invoke-Recorded 'baseline-revision' $git @('rev-parse', '--verify', "${BaselineRevision}^{commit}")
        if ($revision.exitCode -ne 0) { throw 'Baseline revision cannot be resolved.' }
        $result.baselineCommit = [IO.File]::ReadAllText($revision.stdout).Trim()
    }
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
    if ($extractAdmission) {
        $names += @('EtgMultiplayerProjectileDescriptor.cs', 'EtgMultiplayerTeamEntryWire.cs')
        $memberNames = @('EtgMultiplayerIdentity.cs', 'EtgMultiplayerSession.cs', 'EtgMultiplayerMod.cs')
        $fixtures.production += 'PlayerShotAdmissionTests.cs'
    }
    $relayCases = @(
        'relay1069-live-hello-birth', 'relay1069-reconnect-birth', 'relay1069-terminal-bit-produced',
        'relay1069-terminal-bit-decoded', 'relay1069-terminal-does-not-admit', 'relay1069-same-pump-birth-before-end',
        'relay1069-wouldblock-waits-before-end', 'relay1069-expiry-releases-end', 'relay1069-born-target-ends-directly',
        'relay1069-end-only-and-live-window', 'relay1069-end-first-keeps-tombstone', 'relay1069-unknown-terminal-keeps-targets',
        'relay1069-live-cache-is-not-terminal', 'relay1069-same-tuple-progress', 'relay1069-rejected-and-stale-records',
        'relay1069-no-hello-no-admission', 'relay1069-namespace-retirement', 'relay1069-unsent-end-contract',
        'relay1069-independent-target-ending', 'relay1069-wrapped-pose-end-headers'
    )
    if ($Relay) {
        $fixtures.production += 'PlayerShotRelayTests.cs'
        $requiredFailureMessages = [ordered]@{
            'relay1069-live-hello-birth' = 'Fresh live relay missed the accepted recipient.'
            'relay1069-reconnect-birth' = 'Fresh live relay missed the reconnected recipient.'
            'relay1069-terminal-bit-produced' = 'Local End did not encode TerminalReplay.'
            'relay1069-terminal-bit-decoded' = 'TerminalReplay bit rejected by frame decoder.'
            'relay1069-same-pump-birth-before-end' = 'Pending relay birth was skipped before End.'
            'relay1069-wouldblock-waits-before-end' = 'Blocked terminal birth did not attempt pose first.'
            'relay1069-independent-target-ending' = 'Pending relay birth was skipped before End.'
            'relay1069-wrapped-pose-end-headers' = 'Pending relay birth was skipped before End.'
        }
        $requiredFailures = @($requiredFailureMessages.Keys)
    }
    $suites = @('production', 'model')
    $recoveryCases = @()
    if ($Recovery) {
        $memberNames += @('EtgMultiplayerReconnect.cs', 'EtgMultiplayerVitals.cs')
        $fixtures.recovery = $fixtures.production + @('PlayerShotRelayTests.cs', 'PlayerShotRecoveryTests.cs')
        $suites = @('recovery')
        $requiredFailureMessages = [ordered]@{}
        foreach ($gate in @('recovery', 'transport')) {
            $messages = [ordered]@{
                'local-capture' = 'Local capture retained a recovery recipient before birth.'
                'relay-capture' = 'Relay capture retained a recovery recipient before birth.'
                'local-live-admission' = 'Fresh local sampling admitted a recovery recipient.'
                'relay-live-admission' = 'Fresh relay ingress admitted a recovery recipient.'
                'local-unborn-end' = 'Unborn local End remained reserved behind recovery.'
                'relay-unborn-end' = 'Unborn relay End remained reserved behind recovery.'
            }
            foreach ($case in $messages.Keys) {
                $caseName = "recovery1077-$case-$gate"
                $recoveryCases += $caseName
                $requiredFailureMessages[$caseName] = $messages[$case]
            }
        }
        $requiredFailureMessages['recovery1077-local-same-tuple-rejoin'] = 'Local recovery did not replace the retired same-tuple target on fresh sampling.'
        $requiredFailureMessages['recovery1077-relay-same-tuple-rejoin'] = 'Relay recovery did not replace the retired same-tuple target on fresh ingress.'
        $requiredFailureMessages['recovery1077-capacity-multiple-scans'] = 'Recovery-only unborn entries exhausted local capacity across normal production scans.'
        $requiredFailureMessages['recovery1077-mixed-target-ending'] = 'Unborn recovery recipient pinned a completed healthy target.'
        $requiredFailures = @($requiredFailureMessages.Keys)
        $recoveryCases += @('recovery1077-local-same-tuple-rejoin', 'recovery1077-relay-same-tuple-rejoin',
            'recovery1077-born-local-end', 'recovery1077-born-relay-end', 'recovery1077-capacity-multiple-scans',
            'recovery1077-mixed-target-ending', 'recovery1077-client-scope', 'recovery1077-wouldblock-keeps-end',
            'recovery1077-disconnect-rebind')
        if ($RecoveryDelta) {
            $recoveryCases = @('recovery1077-local-same-tuple-rejoin', 'recovery1077-capacity-multiple-scans')
            $deltaMessages = [ordered]@{}
            foreach ($caseName in $recoveryCases) { $deltaMessages[$caseName] = $requiredFailureMessages[$caseName] }
            $requiredFailureMessages = $deltaMessages
            $requiredFailures = @($requiredFailureMessages.Keys)
        }
        $result.recoveryCases = $recoveryCases
    }
    $fixtureNames = @(foreach ($suite in $suites) { $fixtures[$suite] }) | Select-Object -Unique
    foreach ($name in $fixtureNames) {
        $path = Join-Path $Out $name
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $path
        $generated.Add($path)
    }
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $path = Join-Path $Out $name
        Copy-Item -LiteralPath (Join-Path $GameDirectory "BepInEx/core/$name") -Destination $path
        $generated.Add($path)
    }
    $controls = @('candidate')
    if (-not $CandidateOnly) { $controls += 'baseline' }
    if ($Mutation -eq 'NoRecordFilter') { $controls += 'no-record-filter' }
    foreach ($control in $controls) {
        foreach ($name in ($names + $memberNames)) {
            $path = Join-Path $Out "$control-$name"
            $generated.Add($path)
            if ($control -ne 'baseline') {
                Copy-Item -LiteralPath (Join-Path $project "src/$name") -Destination $path
            } else {
                $source = Invoke-Recorded "baseline-source-$name" $git @('show', "$($result.baselineCommit):src/$name") $path
                if ($source.exitCode -ne 0) { throw "Baseline source unavailable: $name" }
            }
        }
        if ($control -eq 'no-record-filter') {
            $path = Join-Path $Out "$control-EtgMultiplayerPlayerShotProduction.cs"
            $text = [IO.File]::ReadAllText($path)
            $pattern = [regex]::new('entry\.local == null && \(entry\.record == null\s*\|\| BitConverter\.ToUInt32\(entry\.header, 8\) != BitConverter\.ToUInt32\(first\.header, 8\)\)')
            if ($pattern.Matches($text).Count -ne 1) { throw 'NoRecordFilter requires exactly one current pose-batch record filter.' }
            $text = $pattern.Replace($text, 'entry.local == null && BitConverter.ToUInt32(entry.header, 8) != BitConverter.ToUInt32(first.header, 8)', 1)
            [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false))
        }
        if ($extractAdmission) {
            $extracted = Join-Path $Out "$control-AdmissionMembers.cs"
            $generated.Add($extracted)
            & (Join-Path $PSScriptRoot 'extract_player_shot_admission.ps1') -Source $Out -Prefix "$control-" -Out $extracted -Recovery:$Recovery
        }
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    $candidateCases = @{}
    foreach ($control in $controls) {
        foreach ($suite in $suites) {
            $name = "$control-$suite"
            $executable = Join-Path $Out "$name.exe"
            $generated.Add($executable)
            $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
                "/out:$executable", "/reference:$(Join-Path $Out '0Harmony.dll')",
                "/reference:$(Join-Path $framework 'System.dll')", "/reference:$(Join-Path $framework 'System.Core.dll')")
            if ([IO.File]::ReadAllText((Join-Path $Out "$control-EtgMultiplayerProtocol.cs")) -match '\bclass\s+ShotRecordLayout\b') {
                $arguments += '/define:SHOT_LAYOUT_380'
            }
            $arguments += @(foreach ($file in $names) { Join-Path $Out "$control-$file" })
            $arguments += @(foreach ($file in $fixtures[$suite]) { Join-Path $Out $file })
            if ($Recovery) {
                $defines = '/define:PLAYER_SHOT_RECOVERY1077'
                if ($RecoveryDelta) { $defines += ',PLAYER_SHOT_RECOVERY1077_DELTA' }
                $arguments += $defines
            }
            if ($extractAdmission -and $suite -ne 'model') {
                $arguments += Join-Path $Out "$control-AdmissionMembers.cs"
                if ($control -ne 'baseline') {
                    $arguments += @('/define:STOCK_CATALOG_HELLO', (Join-Path $project 'src/EtgMultiplayerCompatCatalogHello.cs'),
                        (Join-Path $PSScriptRoot 'StockPickupWireMapStub.cs'))
                }
            }
            $compile = Invoke-Recorded "$name-compile" $compiler $arguments
            if ($compile.exitCode -ne 0) { throw "$name compilation failed; not a valid negative control." }
            $test = Invoke-Recorded "$name-test" $executable @()
            $lines = @(Get-Content -LiteralPath $test.stdout)
            $checks = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
            $failures = @($lines | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { ($_ -split ' ')[1] })
            $errors = @($lines | Where-Object { $_ -match '^ERROR ' })
            $summaries = @($lines | Where-Object { $_ -match ('^PLAYER-SHOT-' + $suite.ToUpperInvariant() + ' ') })
            $suiteResult = [ordered]@{
                control = $control; suite = $suite; exitCode = $test.exitCode
                checks = $checks.Count; failures = $failures; errors = $errors; summary = $summaries
            }
            $result.suites += $suiteResult
            if ($errors.Count -gt 0) { throw "$name has unexpected runtime errors; not a behavioral negative control." }
            if ($summaries.Count -ne 1 -or $checks.Count -eq 0 -or
                $summaries[0] -notmatch ' checks=(\d+) failures=(\d+) .* protocol=(\d+)$') {
                throw "$name did not finish its complete fixture."
            }
            if ([int]$Matches[1] -ne $checks.Count -or [int]$Matches[2] -ne $failures.Count) {
                throw "$name summary does not match its case results."
            }
            if ($Relay -or $CandidateOnly) {
                $expectedChecks = if ($suite -eq 'model') { 16 } elseif ($Relay) { 178 } else { 136 }
                if ($checks.Count -ne $expectedChecks) {
                    $result.status = 'failed'
                    throw "$name expected $expectedChecks checks, got $($checks.Count)."
                }
            }
            if ($Recovery -and $checks.Count -ne $recoveryCases.Count) {
                throw "$name expected $($recoveryCases.Count) checks, got $($checks.Count)."
            }
            if ($extractAdmission) {
                $caseNames = @($checks | ForEach-Object { ($_ -split ' ')[1] })
                if (@($caseNames | Select-Object -Unique).Count -ne $caseNames.Count) { throw "$name has duplicate cases." }
                if ($Recovery -and @(Compare-Object $recoveryCases $caseNames).Count -ne 0) {
                    throw "$name has an incomplete recovery case set."
                }
                if ($suite -eq 'production') {
                    $actualRelay = @($caseNames | Where-Object { $_.StartsWith('relay1069-') })
                    if (@(Compare-Object $relayCases $actualRelay).Count -ne 0) { throw "$name has an incomplete relay case set." }
                }
                if ($control -eq 'candidate') { $candidateCases[$suite] = $caseNames }
                elseif (@(Compare-Object $candidateCases[$suite] $caseNames).Count -ne 0) { throw "$name changed the candidate case set." }
            }
            if ($suite -eq 'production' -and $lines -notcontains 'PASS owner-install-fixture-hooks') {
                throw "$name did not execute the existing owner fixture hooks."
            }
            $expectedFailures = @()
            $expectedMessages = [ordered]@{}
            if ($control -eq 'baseline' -and $suite -eq 'production') { $expectedFailures = $requiredFailures }
            if ($Relay -and $control -eq 'baseline' -and $suite -eq 'production') { $expectedMessages = $requiredFailureMessages }
            if ($Recovery -and $control -eq 'baseline') {
                $expectedFailures = $requiredFailures
                $expectedMessages = $requiredFailureMessages
            }
            if ($control -eq 'no-record-filter' -and $suite -eq 'production') {
                $expectedMessages = [ordered]@{
                    'relay1069-end-only-and-live-window' = 'End-only pose batch passed a null header to BitConverter.'
                }
                $expectedFailures = @($expectedMessages.Keys)
            }
            $expectedExit = if ($expectedFailures.Count -gt 0) { 1 } else { 0 }
            $missing = @($expectedFailures | Where-Object { $failures -notcontains $_ })
            $unexpected = @($failures | Where-Object { $expectedFailures -notcontains $_ })
            if ($test.exitCode -ne $expectedExit -or $missing.Count -gt 0 -or $unexpected.Count -gt 0 -or
                $failures.Count -ne $expectedFailures.Count) {
                $result.status = 'failed'
                throw "$name unexpected behavior: missing=[$($missing -join ',')] unexpected=[$($unexpected -join ',')] exit=$($test.exitCode)"
            }
            if ($expectedMessages.Count -gt 0) {
                foreach ($failure in $expectedMessages.Keys) {
                    $expectedLine = "FAIL $failure :: InvalidOperationException: $($expectedMessages[$failure])"
                    if ($lines -cnotcontains $expectedLine) {
                        $result.status = 'failed'
                        throw "$name missing exact assertion failure: $expectedLine"
                    }
                }
            }
        }
    }
    $result.status = if ($CandidateOnly) { 'passed-offline-candidate-only' } else { 'passed-offline-candidate-and-baseline-negative' }
    $exitCode = 0
    if ($CandidateOnly) { Write-Output "SHOT$issue candidate production136/model16 passed; baseline not requested." }
    else { Write-Output "SHOT$issue candidate fixtures passed; baseline failed exactly the $($requiredFailures.Count) targeted cases with the same fixtures." }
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
        $result.cleanup = 'Removed owned source snapshots, fixture copies, libraries and executables; retained logs, extracted-member line metadata and result.json.'
    } catch {
        $exitCode = 1
        $result.status = 'blocked'
        $result.cleanup = "blocked: $($_.Exception.Message)"
        Write-Output "SHOT$issue cleanup $($result.cleanup)"
    }
    [IO.File]::WriteAllText((Join-Path $Out 'result.json'), ($result | ConvertTo-Json -Depth 8))
}
exit $exitCode
