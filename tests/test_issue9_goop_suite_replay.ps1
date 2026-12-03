param(
    [string]$Root = '',
    [int]$ChildTimeoutMs = 300000
)
# Issue #9 regression replay for the three existing goop suites, compiled with the same csc switches,
# sources and references tools/sync_implementation.ps1 uses for its goop-* actions.  It runs into an
# issue9-owned directory instead of initializing a whole sync run, so the unchanged suites can be re-run
# without touching any other batch's evidence.
#
# It shares the process/evidence machinery with tests/test_goop_source_cause.ps1 instead of keeping a
# second copy of it: that runner is dot-sourced with -EmitHelpers, which defines the helpers and returns
# before any work.  Dot-sourcing runs in this script's scope, so the helper script's parameter defaults
# would overwrite this script's own values - they are captured and restored around the dot-source.
#
# Same contract as the source-cause runner: executed inputs are frozen copies whose identity must equal
# the live input's, every real child is recorded (pid / StartTime / image / bounded wait / kill / drain),
# every retained file is CreateNew + Flush(true) + read-back, the Temp tree is only deleted when ownership
# and liveness are conclusively proven, and a suite verdict is only PASS or FAIL on a defined result - a
# compile error, a crash, a timeout, an unparsable/absent summary or a summary that disagrees with the
# suite's own exit code is INCONCLUSIVE and never counted as a product regression.
#
# Exit codes: 0 PASS, 1 FAIL, 2 ABORTED, 3 INCONCLUSIVE.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }

$selfRoot = $Root
$selfChildTimeoutMs = $ChildTimeoutMs
$selfLabel = $Label
$selfPreFixCommit = $PreFixCommit
$selfPreFixBlobSha = $PreFixBlobSha
$selfExpectCurrentFailure = $ExpectCurrentFailure
. (Join-Path $PSScriptRoot 'test_goop_source_cause.ps1') -EmitHelpers
$Root = $selfRoot
$ChildTimeoutMs = $selfChildTimeoutMs
$Label = $selfLabel
$PreFixCommit = $selfPreFixCommit
$PreFixBlobSha = $selfPreFixBlobSha
$ExpectCurrentFailure = $selfExpectCurrentFailure

$project = Split-Path -Path $PSScriptRoot -Parent
$game = Split-Path -Path $project -Parent
$source = Join-Path $project 'src'
$localRoot = Join-Path $project 'local'
$evidenceParent = Join-Path $localRoot 'issue9-source-cause-20261013'
$helperRunner = Join-Path $PSScriptRoot 'test_goop_source_cause.ps1'
$runId = [guid]::NewGuid().ToString('N')
if (-not $Root) { $Root = Join-Path $evidenceParent ('goop-suites-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
$runnerSelf = $PSCommandPath
$compiler = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$hostImage = (Get-Process -Id $PID).Path
$frameworkRoot = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319"
$refs = @("$frameworkRoot/System.dll", "$frameworkRoot/System.Core.dll")
$core = Join-Path $game 'BepInEx/core'
$dependencies = @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')
$extractor = Join-Path $project 'tools/extract_product_members.ps1'
$roslynRoot = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$roslynAssemblies = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')
$goopSources = @('EtgMultiplayerGoop.cs', 'EtgMultiplayerGoopWire.cs', 'EtgMultiplayerGoopBaseline.cs', 'EtgMultiplayerRatMaze.cs',
    'EtgMultiplayerCompatCustomGoop.cs',
    'EtgMultiplayerProtocol.cs', 'EtgMultiplayerRecoveryReadiness.cs', 'EtgMultiplayerReliableStream.cs')
$common = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerRecoveryReadiness.cs', 'EtgMultiplayerReliableStream.cs')
$suiteFixtures = @('GoopOperationTests.cs', 'GoopEffectAuthorityTests.cs', 'GoopDefinitionTests.cs')
$switches = @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5', '-optimize+', '-target:exe')

# The compiler is an input and is bound before the first build, not after the last one.
if (-not (Test-Path -LiteralPath $compiler)) { throw "COMPILER_BINDING: not found: $compiler" }
if ($compiler -notmatch 'Framework64/v4\.0\.30319/csc\.exe$') {
    throw "COMPILER_BINDING: unexpected compiler path: $compiler"
}
foreach ($required in @($runnerSelf, $helperRunner, $extractor, $hostImage) +
    @($suiteFixtures | ForEach-Object { Join-Path $PSScriptRoot $_ }) +
    @($goopSources | ForEach-Object { Join-Path $source $_ }) +
    @($roslynAssemblies | ForEach-Object { Join-Path $roslynRoot $_ })) {
    if (-not (Test-Path -LiteralPath $required)) { throw "INPUT_BINDING: not found: $required" }
}

# Three suites, each compiled against the frozen tree with the switches the sync implementation uses.
$plans = @(
    @{ name = 'goop-ops'
       members = @{ 'EtgMultiplayerGoop.cs' = @('GoopOp', 'GoopRecord', 'GoopAppend', 'TickGoop', 'BuildGoopOps', 'RemainingTicks',
                        'HandleGoopOps', 'DrainReceivedGoopOps', 'PendingGoopOp', 'pendingGoopOps', 'receivedGoopOps', 'GoopReceiveOpsPerFrame',
                        'ApplyGoopOp', 'GoopAgeReplayedOp', 'IsGoopOpApplied', 'MarkGoopOpApplied',
                        'SettleGoopOp', 'GoopRepairSettled', 'NoteGoopUnresolved', 'MinGoopUnresolved',
                        'RequestGoopReplay', 'RequestGoopBaseline', 'GoopCut', '?hasAppliedGoopSequence', '?goopSnapshotRequired',
                        'GoopJournalCapacity', 'GoopLiveDatagramsPerFrame', 'GoopJournalPruneSlack',
                        'GoopUnresolvedCapacity', 'GoopReplayAgeFloorSeconds', 'GoopBaselineProactiveSeconds')
                    'EtgMultiplayerGoopBaseline.cs' = @('clientGoopBaselinePhase', 'GoopBaselinePhaseIdle') }
       usings = @(); fixture = 'GoopOperationTests.cs'
       extra = @('EtgMultiplayerGoopWire.cs'); extraRefs = @() }
    @{ name = 'goop-effects'
       members = @{ 'EtgMultiplayerGoop.cs' = @('InstallGoopHooks', 'GoopEffectPostfix', 'GoopIgniteCellPostfix',
                        '?GoopEffectAllowed', '?GoopEffectPrefix', '?GoopProcessActorPrefix') }
       usings = @('HarmonyLib', 'System.Reflection'); fixture = 'GoopEffectAuthorityTests.cs'
       extra = @(); extraRefs = @('0Harmony.dll', 'Mono.Cecil.dll') }
    @{ name = 'goop-definitions'
       members = @{ 'EtgMultiplayerGoop.cs' = @('GoopDefinitionCache', 'ResolveGoopDefinition',
                        'goopDefinitions', 'goopDefinitionIndex', 'goopDefinitionByName', 'goopDefinitionsDirty',
                        'goopDefinitionTablesSent', 'GoopDefinitionFingerprint', 'MixBits', 'GoopDefinitionIndexFor',
                        'GoopDefinitionByIndex', 'BuildGoopDefinitionTable', 'HandleGoopDefinitions',
                        'GoopNamedDefinitionCache', 'goopDefinitionCatalogLoaded',
                        'goopDefinitionCatalogScene', 'goopDefinitionCatalogRetryAt', 'IndexGoopCatalogEntry',
                        'RefreshGoopDefinitionCatalog', 'TickGoopDefinitionCatalog', 'goopDefinitionPath',
                        'GoopVerifiedDefinitions', 'goopDefinitionVerifiedFrame', 'VerifyGoopDefinitionForFrame',
                        '?GoopDefinitionKey', '?goopReceivedDefinitionKeys', '?goopRegisteredDefinitionKeys',
                        '?MixGoopString', '?MixGoopDefinition', '?MixGoopEffect', '?GoopFingerprintMixer', '?GoopFloatBits',
                        '?goopCustomRegistry', '?ActiveCustomGoops')
                    'EtgMultiplayerGoopBaseline.cs' = @('GoopDefinitionTableFingerprint')
                    'EtgMultiplayerRatMaze.cs' = @('ReferenceComparer') }
       usings = @('System.Runtime.CompilerServices'); fixture = 'GoopDefinitionTests.cs'
       extra = @('EtgMultiplayerGoopWire.cs', 'EtgMultiplayerCompatCustomGoop.cs'); extraRefs = @() }
)

$evidenceWrites = @()
$evidenceErrors = @()
$results = @()
$childRecords = @()
$failure = $null
$identityBefore = @()
$inputFence = $null
$scratchInfo = $null
$scratchOwned = $null
$frozenInputs = @()
$frozenIdentity = $null
$outGuard = $null
$evidenceRootCreated = $false
$status = 'ABORTED'
$startedUtc = (Get-Date).ToUniversalTime().ToString('o')

try {
    $outGuard = Assert-NewEvidenceRoot -Path $Root -LocalRoot $localRoot -Purpose 'goop-suite-replay-evidence'
    New-Item -ItemType Directory -Path $Root -ErrorAction Stop | Out-Null
    $evidenceRootCreated = $true
    $createdChain = Get-ReparseChain $Root
    if (-not $createdChain.safe) { throw 'OUTPUT_GUARD: the created evidence root has an unsafe ancestor chain' }

    $scratchOwned = New-OwnedScratch -Prefix 'issue9-goop-suite-replay-' -RunId $runId
    $scratch = $scratchOwned.path
    $freezeSpecs = @()
    foreach ($file in $goopSources) {
        $freezeSpecs += @{ role = ('src/' + $file); live = (Join-Path $source $file); rel = ('frozen/src/' + $file) }
    }
    foreach ($file in $suiteFixtures) {
        $freezeSpecs += @{ role = ('tests/' + $file); live = (Join-Path $PSScriptRoot $file); rel = ('frozen/tests/' + $file) }
    }
    $freezeSpecs += @{ role = 'tests/test_issue9_goop_suite_replay.ps1'; live = $runnerSelf; rel = 'frozen/tests/test_issue9_goop_suite_replay.ps1' }
    $freezeSpecs += @{ role = 'tests/test_goop_source_cause.ps1'; live = $helperRunner; rel = 'frozen/tests/test_goop_source_cause.ps1' }
    $freezeSpecs += @{ role = 'tools/extract_product_members.ps1'; live = $extractor; rel = 'frozen/tools/extract_product_members.ps1' }
    foreach ($assembly in $roslynAssemblies) {
        $freezeSpecs += @{ role = ('tools/sync_audit/bin/Debug/net8.0/' + $assembly); live = (Join-Path $roslynRoot $assembly)
            rel = ('frozen/tools/sync_audit/bin/Debug/net8.0/' + $assembly) }
    }
    foreach ($dependency in $dependencies) {
        $freezeSpecs += @{ role = ('BepInEx/core/' + $dependency); live = (Join-Path $core $dependency); rel = $dependency }
    }
    $frozenInputs = Copy-FrozenInputs -Scratch $scratch -Specs $freezeSpecs
    $frozenSrc = Join-Path $scratch 'frozen/src'
    $frozenTests = Join-Path $scratch 'frozen/tests'
    $frozenExtractor = Join-Path $scratch 'frozen/tools/extract_product_members.ps1'

    $bindSpecs = @()
    foreach ($file in $goopSources) { $bindSpecs += @{ role = ('src/' + $file); path = (Join-Path $source $file); kind = 'live'; frozen = $true } }
    foreach ($file in $suiteFixtures) { $bindSpecs += @{ role = ('tests/' + $file); path = (Join-Path $PSScriptRoot $file); kind = 'live'; frozen = $true } }
    $bindSpecs += @{ role = 'tests/test_issue9_goop_suite_replay.ps1'; path = $runnerSelf; kind = 'live'; frozen = $true }
    $bindSpecs += @{ role = 'tests/test_goop_source_cause.ps1'; path = $helperRunner; kind = 'live'; frozen = $true }
    $bindSpecs += @{ role = 'tools/extract_product_members.ps1'; path = $extractor; kind = 'live'; frozen = $true }
    foreach ($assembly in $roslynAssemblies) { $bindSpecs += @{ role = ('roslyn/' + $assembly); path = (Join-Path $roslynRoot $assembly); kind = 'live'; frozen = $true } }
    foreach ($dependency in $dependencies) { $bindSpecs += @{ role = ('BepInEx/core/' + $dependency); path = (Join-Path $core $dependency); kind = 'live'; frozen = $true } }
    $bindSpecs += @{ role = 'compiler/csc.exe'; path = $compiler; kind = 'live'; frozen = $false }
    $bindSpecs += @{ role = 'host/pwsh.exe'; path = $hostImage; kind = 'live'; frozen = $false }
    foreach ($entry in $frozenInputs) { $bindSpecs += @{ role = $entry.role; path = $entry.frozen; kind = 'frozen'; frozen = $true } }
    $identityBefore = @($bindSpecs | ForEach-Object {
        $identity = Identity $_.path
        $identity['role'] = $_.role; $identity['kind'] = $_.kind; $identity['frozenCopy'] = $_.frozen
        $identity
    })
    foreach ($entry in $frozenInputs) {
        $live = @($identityBefore | Where-Object { $_.kind -eq 'live' -and $_.path -eq $entry.live })[0]
        if (-not $live) { throw "FREEZE: no live identity bound for $($entry.role)" }
        if ($live.sha256 -ne $entry.sha256 -or $live.size -ne $entry.size) {
            throw "FREEZE[$($entry.role)]: the live input moved between the freeze copy and the identity bind"
        }
    }
    $frozenIdentity = [ordered]@{ count = $frozenInputs.Count; entries = $frozenInputs
        allIdenticalToLiveAtBind = $true; executionUsesFrozenCopies = $true }
    # The retained artefact is the identity, not a second copy of the inputs.
    Write-CaseEvidence -Path (Join-Path $Root 'input-sha256.before.json') -Text ($identityBefore | ConvertTo-Json -Depth 6) | Out-Null

    foreach ($plan in $plans) {
        $work = Join-Path $scratch $plan.name
        New-Item -ItemType Directory -Path $work -ErrorAction Stop | Out-Null
        $evidence = Join-Path $Root $plan.name
        New-Item -ItemType Directory -Path $evidence -ErrorAction Stop | Out-Null
        $extracted = Join-Path $work 'ProductMembers.cs'
        & $frozenExtractor -Source $frozenSrc -Out $extracted -Usings $plan.usings -Members $plan.members
        $exe = Join-Path $work ($plan.name + '.exe')
        $arguments = $switches + @("-out:$exe") + @($refs + @($plan.extraRefs | ForEach-Object { Join-Path $scratch $_ }) | ForEach-Object { "-r:$_" }) +
            @($common | ForEach-Object { Join-Path $frozenSrc $_ }) + @($plan.extra | ForEach-Object { Join-Path $frozenSrc $_ }) +
            @($extracted, (Join-Path $frozenTests $plan.fixture))
        $compile = Invoke-BoundedChild -Name ($plan.name + '.compile') -File $compiler -Arguments (@('-noconfig') + $arguments) -TimeoutMs $ChildTimeoutMs
        $childRecords += ,$compile.record
        $written = @()
        $written += Write-CaseEvidence -Path (Join-Path $evidence 'compile.log') -Text $compile.stdout
        if ($compile.stderr) { $written += Write-CaseEvidence -Path (Join-Path $evidence 'compile.stderr.log') -Text $compile.stderr }
        $run = $null
        $observed = 'inconclusive'
        $reason = ''
        $checks = $null
        $failures = $null
        $summaryLine = ''
        $summaryLines = 0
        if (-not $compile.record.started) {
            $observed = 'launch-error'; $reason = "compiler start failed: $($compile.record.startError)"
        } elseif ($compile.record.timedOut) {
            $observed = 'harness-timeout'; $reason = 'the compiler exceeded its bounded wait'
        } elseif (-not $compile.record.terminal) {
            $observed = 'harness-unknown'; $reason = 'the compiler lifetime is not proven terminal'
        } elseif (-not $compile.record.drainComplete) {
            $observed = 'harness-unknown'; $reason = 'the compiler output did not drain'
        } elseif ($compile.record.exitCode -ne 0) {
            $observed = 'compile-error'; $reason = "csc exit $($compile.record.exitCode)"
        } else {
            $run = Invoke-BoundedChild -Name ($plan.name + '.run') -File $exe -Arguments @() -TimeoutMs $ChildTimeoutMs
            $childRecords += ,$run.record
            $written += Write-CaseEvidence -Path (Join-Path $evidence 'run.log') -Text $run.stdout
            if ($run.stderr) { $written += Write-CaseEvidence -Path (Join-Path $evidence 'run.stderr.log') -Text $run.stderr }
            $lines = @($run.stdout -split "`r?`n")
            $summaryMatches = @($lines | Where-Object { $_ -match 'checks=(\d+) failures=(\d+)' })
            $summaryLines = $summaryMatches.Count
            if (-not $run.record.started) {
                $observed = 'launch-error'; $reason = "suite start failed: $($run.record.startError)"
            } elseif ($run.record.timedOut) {
                $observed = 'harness-timeout'; $reason = 'the suite exceeded its bounded wait'
            } elseif (-not $run.record.terminal) {
                $observed = 'harness-unknown'; $reason = 'the suite lifetime is not proven terminal'
            } elseif (-not $run.record.drainComplete) {
                $observed = 'harness-unknown'; $reason = 'the suite output did not drain'
            } elseif ($summaryMatches.Count -ne 1) {
                $observed = 'no-summary'; $reason = "expected exactly one 'checks=/failures=' line, found $($summaryMatches.Count)"
            } else {
                $summaryLine = $summaryMatches[0]
                $parsed = [regex]::Match($summaryLine, 'checks=(\d+) failures=(\d+)')
                $checks = [int]$parsed.Groups[1].Value
                $failures = [int]$parsed.Groups[2].Value
                if ($failures -gt 0 -and $run.record.exitCode -eq 1) {
                    $observed = 'product-fail'
                } elseif ($failures -eq 0 -and $run.record.exitCode -eq 0) {
                    $observed = 'product-pass'
                } else {
                    $observed = 'inconsistent-exit'
                    $reason = "summary failures=$failures disagrees with exit=$($run.record.exitCode)"
                }
            }
        }
        $undecided = -not ($observed -eq 'product-pass' -or $observed -eq 'product-fail')
        $results += [ordered]@{
            name = $plan.name; expectation = 'product-pass'; observed = $observed; reason = $reason
            matched = ($observed -eq 'product-pass'); undecided = $undecided
            definedProductFailure = ($observed -eq 'product-fail')
            checks = $checks; failures = $failures; summaryLine = $summaryLine; summaryLineCount = $summaryLines
            compile = $compile.record
            run = if ($run) { $run.record } else { $null }
            compileCommand = @($compiler, '-noconfig') + $arguments
            runCommand = @($exe)
            evidence = $written
        }
        if (-not $compile.record.started -or $compile.record.timedOut -or $compile.record.exitCode -ne 0) {
            @(@($compile.stdout, $compile.stderr) -split "`r?`n") | Where-Object { $_ } | Write-Host
        }
        if ($run) { @($run.stdout -split "`r?`n") | Where-Object { $_ -match 'checks=' } | Write-Host }
        Write-Host ("SUITE {0} compile={1} run={2} observed={3} checks={4} failures={5} {6}" -f
            $plan.name, $compile.record.exitCode, $(if ($run) { $run.record.exitCode } else { $null }), $observed, $checks, $failures, $reason)
    }

    $inputFence = Test-InputFence $identityBefore @($bindSpecs | ForEach-Object { $_.path })
    if (-not $inputFence.stable) {
        throw "INPUT_FENCE: inputs changed during the run: $($inputFence.drifted -join ', ')"
    }
} catch {
    $failure = $_
    if (-not $inputFence) {
        $inputFence = [ordered]@{ stable = $false; drifted = @(); after = @()
            note = 'fence not reached: ' + $failure.Exception.Message }
    }
} finally {
    if ($scratchOwned) { $scratchInfo = Remove-OwnedScratch -Owned $scratchOwned -Children $childRecords }
    else { $scratchInfo = [ordered]@{ created = $false; removed = $null; residue = $null; blockedReason = @('scratch was never created') } }
    $red = @($results | Where-Object { -not $_.undecided -and -not $_.matched })
    $undecidedResults = @($results | Where-Object { $_.undecided })
    $cleanupOk = [bool]($scratchInfo.removed -eq $true -and $scratchInfo.residue -eq $false)
    $evidenceOk = ($evidenceErrors.Count -eq 0)
    $fenceOk = [bool]$inputFence.stable
    if ($failure) { $status = 'ABORTED' }
    elseif (-not $evidenceRootCreated) { $status = 'ABORTED' }
    elseif (-not $fenceOk) { $status = 'ABORTED' }
    elseif (-not $cleanupOk) { $status = 'FAIL' }
    elseif (-not $evidenceOk) { $status = 'FAIL' }
    elseif ($results.Count -eq 0) { $status = 'ABORTED' }
    elseif ($red.Count -gt 0) { $status = 'FAIL' }
    elseif ($undecidedResults.Count -gt 0) { $status = 'INCONCLUSIVE' }
    else { $status = 'PASS' }
    $outputs = @()
    if ($evidenceRootCreated) { $outputs = @(Get-ChildItem -LiteralPath $Root -File -Recurse | ForEach-Object { Identity $_.FullName }) }
    $result = [ordered]@{
        status = $status; issue = 9; action = 'issue9-goop-suite-replay'; runner = 'tests/test_issue9_goop_suite_replay.ps1'
        runId = $runId; startedUtc = $startedUtc; finishedUtc = (Get-Date).ToUniversalTime().ToString('o')
        error = $(if ($failure) { $failure.Exception.Message } else { $null })
        nativeUnityExecution = $false; realCaptureWireApply = $true
        childTimeoutMs = $ChildTimeoutMs; exitCodeContract = @{ '0' = 'PASS'; '1' = 'FAIL'; '2' = 'ABORTED'; '3' = 'INCONCLUSIVE' }
        helperRunner = $helperRunner
        results = $results
        counts = [ordered]@{ suites = $results.Count
            suitesPassed = @($results | Where-Object { $_.observed -eq 'product-pass' }).Count
            suitesRed = @($red | ForEach-Object { $_.name }); suitesUndecided = @($undecidedResults | ForEach-Object { $_.name })
            checks = @($results | Where-Object { $null -ne $_.checks } | ForEach-Object { $_.checks } | Measure-Object -Sum).Sum
            failures = @($results | Where-Object { $null -ne $_.failures } | ForEach-Object { $_.failures } | Measure-Object -Sum).Sum }
        inputs = [ordered]@{ bound = $identityBefore; frozen = $frozenIdentity; fence = $inputFence }
        outputs = $outputs
        scratch = $scratchInfo
        evidence = [ordered]@{ directory = $(if ($evidenceRootCreated) { $Root } else { $null })
            guard = $outGuard; created = $evidenceRootCreated
            writes = $evidenceWrites; errors = $evidenceErrors }
        sources = [ordered]@{ extractor = [ordered]@{ live = $extractor; frozen = $frozenExtractor }
            compiler = @($identityBefore | Where-Object { $_.role -eq 'compiler/csc.exe' })[0]
            host = $hostImage; helper = $helperRunner
            powerShellVersion = $PSVersionTable.PSVersion.ToString()
            roslyn = @($roslynAssemblies | ForEach-Object { Join-Path $roslynRoot $_ }) }
    }
    if ($evidenceRootCreated) {
        # result.json carries the status as it was computed; a write that fails below can still turn the
        # verdict into FAIL, so the final status and the superseded flag are recorded next to the write
        # record (and printed on stdout) instead of being silently written into the past.
        $recordedStatus = $status
        $resultWrite = Write-CaseEvidence -Path (Join-Path $Root 'result.json') -Text ($result | ConvertTo-Json -Depth 12)
        if ($evidenceErrors.Count -gt 0 -and $status -eq 'PASS') { $status = 'FAIL' }
        Write-CaseEvidence -Path (Join-Path $Root 'result.write.json') -Text ([ordered]@{
            note = 'write record for result.json (CreateNew + Flush(true) + read-back)'
            recordedStatus = $recordedStatus; finalStatus = $status; superseded = ($recordedStatus -ne $status)
            runId = $runId
            result = $resultWrite; evidenceErrors = $evidenceErrors; scratch = $scratchInfo } | ConvertTo-Json -Depth 8) | Out-Null
        if ($evidenceErrors.Count -gt 0 -and $status -eq 'PASS') { $status = 'FAIL' }
    }
}
if (-not $evidenceRootCreated) {
    $guardPath = if ($outGuard) { $outGuard.path } else { $Root }
    Write-Output ("GOOP_SUITE_REPLAY_ABORTED status=ABORTED no evidence directory was created (refused or unsafe output path: {0})" -f $guardPath)
    exit 2
}
Write-Output ("GOOP_SUITE_REPLAY {0} status={1} suites={2} passed={3} red={4} undecided={5} checks={6}" -f
    $Root, $status, $results.Count,
    @($results | Where-Object { $_.observed -eq 'product-pass' }).Count,
    @($results | Where-Object { -not $_.undecided -and -not $_.matched }).Count,
    @($results | Where-Object { $_.undecided }).Count,
    @($results | Where-Object { $null -ne $_.checks } | ForEach-Object { $_.checks } | Measure-Object -Sum).Sum)
if ($status -eq 'PASS') { exit 0 }
if ($status -eq 'FAIL') {
    throw ("Goop suite replay failed (status FAIL): red=$(@($results | Where-Object { -not $_.undecided -and -not $_.matched } | ForEach-Object { $_.name }) -join ',') " +
        "cleanup=$($scratchInfo.removed) evidenceErrors=$($evidenceErrors.Count); evidence retained in $Root")
}
if ($status -eq 'INCONCLUSIVE') {
    Write-Output ("GOOP_SUITE_REPLAY_INCONCLUSIVE no defined product regression; undefined exits only: " +
        (@($results | Where-Object { $_.undecided } | ForEach-Object { "$($_.name)=$($_.observed)" }) -join ',') + "; evidence in $Root")
    exit 3
}
Write-Output ("GOOP_SUITE_REPLAY_ABORTED status=ABORTED reason={0}; evidence in {1}" -f
    $(if ($failure) { $failure.Exception.Message } else { 'no failure recorded' }), $Root)
exit 2
