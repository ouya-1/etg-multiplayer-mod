param([Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$tool = Join-Path $project 'tools/prune_local.ps1'
$Output = [IO.Path]::GetFullPath($Output)
if (-not $Output.StartsWith((Join-Path $project 'local') + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $Output)) { throw 'NEW_LOCAL_TEST_OUTPUT_REQUIRED' }
$null = New-Item -ItemType Directory -Path $Output
$checks = [Collections.Generic.List[object]]::new()
$cases = [Collections.Generic.List[object]]::new()
$receipts = [Collections.Generic.List[object]]::new()
$stamp = Get-Date -Format 'HHmmssfff'
$day = [datetime]::Today.AddDays(-1).ToString('yyyyMMdd')
$failure = $null
$interrupted = [Collections.Generic.List[object]]::new()
$inputs = @(
    'tools/prune_local.ps1', 'tools/prune_local_admission.ps1', 'tools/prune_local_execution.ps1',
    'tools/PruneLocalFileLease.cs', 'tools/prune_local_policy.json', 'tools/prune_local_outputs.ps1',
    'tests/PruneLocalExecution.ps1', 'tests/PruneLocalExecutionChild.ps1'
) | ForEach-Object {
    $path = Join-Path $project $_
    @{ path = $_; bytes = (Get-Item -LiteralPath $path).Length; sha256 = (Get-FileHash -LiteralPath $path).Hash }
}

function Check([bool]$Ok, [string]$Name) {
    $checks.Add(@{ name = $Name; passed = $Ok })
    if (-not $Ok) { throw "FAIL $Name" }
}
function Save-Json([string]$Path, $Value) {
    $Value | ConvertTo-Json -Depth 24 | Set-Content -LiteralPath $Path -Encoding utf8NoBOM
}
function Identity([string]$Path) {
    $item = Get-Item -LiteralPath $Path
    return @{ path = [IO.Path]::GetRelativePath($project, $item.FullName).Replace('\', '/')
        bytes = $item.Length; sha256 = (Get-FileHash -LiteralPath $item.FullName).Hash }
}
function Invoke-Entry([hashtable]$Arguments) {
    $lines = [Collections.Generic.List[string]]::new()
    $errorText = $null
    try { & $tool @Arguments | ForEach-Object { $lines.Add([string]$_) } }
    catch { $errorText = $_.Exception.Message }
    $result = ($lines -join "`n") | ConvertFrom-Json -AsHashtable
    $receipts.Add(@{ result = $result; error = $errorText })
    return @{ data = $result; error = $errorText }
}
function New-Case([string]$Name, [int]$Count = 1) {
    $scope = "local/prune-execution-synthetic-$day-$stamp-$($cases.Count)"
    $dir = Join-Path $project $scope
    $null = New-Item -ItemType Directory -Path $dir
    $source = @{ syntheticFixture = $true; status = 'SYNTHETIC_NOT_PRODUCT_TEST'
        runnerSha256 = '934961E06DC6FD96C86E4E154AA1ADD149032C392E41FB4DBD4480BD5EDCA583'
        ilOutput = @("synthetic duplicated output $Name"); compileOutput = @("synthetic compiler output $Name") }
    Save-Json (Join-Path $dir 'result.json') $source
    $generator = Identity (Join-Path $project 'tests/test_floor_readiness_native.ps1')
    $generator.commit = 'ce1b08115262fce7f1be7d54b0426a8476bc6b49'
    $entries = @()
    $names = @('il-test.log', 'real-api-compile.log')
    $fields = @('ilOutput', 'compileOutput')
    for ($i = 0; $i -lt $Count; $i++) {
        $targetPath = Join-Path $dir $names[$i]
        [IO.File]::WriteAllText($targetPath, ($source[$fields[$i]] -join "`r`n") + "`r`n", [Text.UTF8Encoding]::new($false))
        $entries += @{ id = "file$i"; target = (Identity $targetPath); retained = (Identity (Join-Path $dir 'result.json'))
            provenance = @{ kind = 'result-log-crlf-v1'; field = $fields[$i]; basis = "native-runner.$($fields[$i])"; generator = $generator } }
    }
    $manifestPath = Join-Path $Output "$Name-admission.json"
    Save-Json $manifestPath @{ schema = 'prune-admission-v1'; before = [datetime]::Today.ToString('yyyy-MM-dd')
        scopes = @($scope); entries = $entries }
    $reviewPath = Join-Path $Output "$Name-review.json"
    Save-Json $reviewPath @{ schema = 'prune-execution-review-v1'; admission = (Identity $manifestPath)
        reviewer = 'synthetic execution test'; issue = 'http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/20'
        reviewedAtUtc = [datetime]::UtcNow.ToString('o')
        entries = @($entries | ForEach-Object { @{ id = $_.id; currentUse = 'NONE'; producerStopped = $true
            regenerable = $true; reason = 'Synthetic duplicate of retained result, not a game result.'
            consumerReview = 'Only this test owns the synthetic generated log; negative cases deliberately add a competing handle.' } }) }
    $case = @{ name = $Name; directory = $dir; scope = $scope; review = $reviewPath
        manifest = $manifestPath; entries = $entries }
    $cases.Add($case)
    return $case
}
function Prepare($Case) {
    $r = Invoke-Entry @{ PrepareManifest = $Case.review }
    Check (-not $r.error -and $r.data.status -eq 'PREPARED_NOT_APPLIED') "$($Case.name): prepared ($($r.error))"
    Check ($r.data.deletedCount -eq 0) "$($Case.name): prepare is read-only"
    $actualBytes = 0L
    foreach ($entry in $Case.entries) { $actualBytes += (Get-Item -LiteralPath (Join-Path $project $entry.target.path)).Length }
    Check ($r.data.logicalBytes -eq $actualBytes -and $actualBytes -gt 0) "$($Case.name): plan bytes independently measured"
    return $r.data
}
function Apply($Plan) {
    return Invoke-Entry @{ ApplyPlan = $Plan.plan; ApprovePlanSha256 = $Plan.planSha256; ConfirmQuiescent = $true }
}
function Assert-TargetsPresent($Case) {
    foreach ($entry in $Case.entries) {
        Check (Test-Path -LiteralPath (Join-Path $project $entry.target.path)) "$($Case.name): no partial preflight deletion"
    }
}
function Assert-SyntheticMove([string]$Source, [string]$Destination) {
    $prefix = (Join-Path $project "local/prune-execution-synthetic-$day-$stamp-")
    foreach ($path in @($Source, $Destination)) {
        $full = [IO.Path]::GetFullPath($path)
        if (-not $full.StartsWith($prefix, [StringComparison]::Ordinal) -or $full -cne $path) {
            throw 'SYNTHETIC_MOVE_OUTSIDE_DECLARED_TEST_SCOPES'
        }
    }
    $item = Get-Item -LiteralPath $Source -Force
    while ($item) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SYNTHETIC_MOVE_REPARSE' }
        $item = if ($item -is [IO.FileInfo]) { $item.Directory } else { $item.Parent }
    }
    if (Test-Path -LiteralPath $Destination) { throw 'SYNTHETIC_MOVE_DESTINATION_EXISTS' }
}
function New-GeneratedCase([string]$Name, [bool]$Finish = $true, [string]$Outcome = 'PASS') {
    . (Join-Path $project 'tools/prune_local_outputs.ps1')
    $scope = "local/prune-output-synthetic-$([datetime]::Today.ToString('yyyyMMdd'))-$stamp-$($cases.Count)"
    $dir = Join-Path $project $scope
    $run = Start-PruneOutputRun -Output $dir -Producer $PSCommandPath -GeneratedNames @(
        'Generated.cs', 'Generated.exe', 'generated.log', 'optional.log')
    [IO.File]::WriteAllText((Join-Path $dir 'Generated.cs'),
        'public static class Generated { public static int Main() { return 0; } }')
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    & $csc /nologo /target:exe "/out:$(Join-Path $dir 'Generated.exe')" (Join-Path $dir 'Generated.cs')
    if ($LASTEXITCODE -ne 0) { throw 'SYNTHETIC_COMPILER_FAILED' }
    & (Join-Path $dir 'Generated.exe')
    if ($LASTEXITCODE -ne 0) { throw 'SYNTHETIC_EXECUTABLE_FAILED' }
    [IO.File]::WriteAllText((Join-Path $dir 'generated.log'), 'Synthetic completed producer, not a product test.')
    if ($Finish) { $completed = Complete-PruneOutputRun $run $Outcome }
    else { $completed = @{ path = "$scope/run-completed.json"; bytes = 0; sha256 = ('0' * 64) } }
    $entries = @(foreach ($name in @('Generated.cs', 'Generated.exe', 'generated.log')) {
        @{ id = $name.Replace('.', '-'); target = (Identity (Join-Path $dir $name)); retained = $completed
            provenance = @{ kind = 'recorded-generated-output-v1' } }
    })
    $manifestPath = Join-Path $Output "$Name-admission.json"
    Save-Json $manifestPath @{ schema = 'prune-generated-admission-v1'; before = [datetime]::Today.ToString('yyyy-MM-dd')
        scopes = @($scope); entries = $entries }
    $reviewPath = Join-Path $Output "$Name-review.json"
    Save-Json $reviewPath @{ schema = 'prune-execution-review-v1'; admission = (Identity $manifestPath)
        reviewer = 'source-bound synthetic output test'; issue = 'http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/20'
        reviewedAtUtc = [datetime]::UtcNow.ToString('o'); entries = @($entries | ForEach-Object {
            @{ id = $_.id; currentUse = 'NONE'; producerStopped = $true; regenerable = $true
                reason = 'Generated by this test after an absent-target start receipt; child compiler and executable exited.'
                consumerReview = 'No current input or rollback use. Source, start/completion identities and test receipt are retained.' }
        }) }
    $case = @{ name = $Name; directory = $dir; scope = $scope; review = $reviewPath; manifest = $manifestPath; entries = $entries }
    $cases.Add($case)
    return $case
}
function Test-InterruptedExecution([string]$PauseAt) {
    $case = New-Case "interrupt-$PauseAt" 2
    $plan = Prepare $case
    $signal = Join-Path $Output "$PauseAt.signal"
    $childScript = Join-Path $PSScriptRoot 'PruneLocalExecutionChild.ps1'
    $pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
    $arguments = @('-NoProfile', '-NonInteractive', '-File', "`"$childScript`"", '-Plan', "`"$($plan.plan)`"",
        '-PlanHash', $plan.planSha256, '-Signal', "`"$signal`"", '-PauseAt', $PauseAt)
    $child = Start-Process -FilePath $pwsh -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $started = $child.StartTime.ToUniversalTime().ToString('o')
    try {
        $deadline = [datetime]::UtcNow.AddSeconds(20)
        while (-not (Test-Path -LiteralPath $signal) -and -not $child.HasExited -and [datetime]::UtcNow -lt $deadline) {
            Start-Sleep -Milliseconds 25
            $child.Refresh()
        }
        Check ((Test-Path -LiteralPath $signal) -and -not $child.HasExited) "${PauseAt}: child confirmed live at exact breakpoint"
        $busy = Invoke-Entry @{ PrepareManifest = $case.review }
        Check ($busy.error -like '*PRUNE_EXECUTION_ALREADY_RUNNING*') "${PauseAt}: concurrent execution refused"
        Stop-Process -InputObject $child -Force
        Check ($child.WaitForExit(5000)) "${PauseAt}: interrupted child confirmed terminal"
    } finally {
        if (-not $child.HasExited) {
            Stop-Process -InputObject $child -Force
            $null = $child.WaitForExit(5000)
        }
        $interrupted.Add(@{ pauseAt = $PauseAt; pid = $child.Id; startedUtc = $started; exited = $child.HasExited
            plan = $plan.plan; signal = $signal })
        $child.Dispose()
    }
    $inspection = Invoke-Entry @{ InspectPlan = $plan.plan }
    Check (-not $inspection.error -and $inspection.data.status -eq 'ATTEMPT_REQUIRES_REVIEW' -and
        -not $inspection.data.ownerProcessLive) "${PauseAt}: interrupted attempt not declared complete"
    $last = $inspection.data.events[-1]
    Check ($last.state -eq 'DELETE_INTENT') "${PauseAt}: intent survived process termination"
    $firstExists = Test-Path -LiteralPath (Join-Path $project $case.entries[0].target.path)
    $secondExists = Test-Path -LiteralPath (Join-Path $project $case.entries[1].target.path)
    Check ($secondExists -and $firstExists -eq ($PauseAt -eq 'BeforeDelete')) "${PauseAt}: exact interrupted filesystem boundary"
    $repeat = Apply $plan
    Check ($repeat.error -like '*PLAN_ALREADY_ATTEMPTED*') "${PauseAt}: no implicit replay after interruption"
}

try {
    $case = New-Case 'success' 2
    $plan = Prepare $case
    $retainedHash = (Get-FileHash -LiteralPath (Join-Path $case.directory 'result.json')).Hash
    $missingConfirmation = Invoke-Entry @{ ApplyPlan = $plan.plan; ApprovePlanSha256 = $plan.planSha256 }
    Check ($missingConfirmation.error -like 'APPLY_DISABLED*') 'explicit quiet confirmation required'
    $wrongHash = Invoke-Entry @{ ApplyPlan = $plan.plan; ApprovePlanSha256 = ('0' * 64); ConfirmQuiescent = $true }
    Check ($wrongHash.error -like '*PLAN_HASH_MISMATCH*') 'exact plan hash required'
    Assert-TargetsPresent $case
    $applied = Apply $plan
    Check (-not $applied.error -and $applied.data.status -eq 'APPLIED') "real handle deletion ($($applied.error))"
    Check ($applied.data.deletedCount -eq 2 -and $applied.data.afterCount -eq 0 -and
        $applied.data.beforeLogicalBytes -eq $applied.data.deletedLogicalBytes) 'exact before/after and logical bytes'
    foreach ($entry in $case.entries) {
        Check (-not (Test-Path -LiteralPath (Join-Path $project $entry.target.path))) 'target absent after handle close'
    }
    Check ((Get-FileHash -LiteralPath (Join-Path $case.directory 'result.json')).Hash -eq $retainedHash) 'retained evidence unchanged'
    Check (Test-Path -LiteralPath $case.directory -PathType Container) 'directory not deleted'
    $events = @(Get-Content -LiteralPath $applied.data.journal | ForEach-Object { $_ | ConvertFrom-Json })
    Check (@($events | Where-Object state -eq 'DELETE_INTENT').Count -eq 2 -and
        @($events | Where-Object state -eq 'DELETED_VERIFIED').Count -eq 2 -and $events[-1].state -eq 'COMPLETE') 'durable per-file journal'
    $duplicate = Apply $plan
    Check ($duplicate.error -like '*PLAN_ALREADY_ATTEMPTED*') 'completed plan cannot be retried'
    $inspection = Invoke-Entry @{ InspectPlan = $plan.plan }
    Check (-not $inspection.error -and $inspection.data.status -eq 'ATTEMPT_COMPLETED') 'read-only completed attempt inspection'

    $case = New-Case 'same-length-tamper'
    $plan = Prepare $case
    $path = Join-Path $project $case.entries[0].target.path
    $bytes = [IO.File]::ReadAllBytes($path); $bytes[0] = $bytes[0] -bxor 1
    [IO.File]::WriteAllBytes($path, $bytes)
    $r = Apply $plan
    Check ($r.error -like '*EVIDENCE_NOT_MATCHED*' -and $r.data.deletedCount -eq 0) 'same-length content change rejected'
    Assert-TargetsPresent $case

    $case = New-Case 'occupied-second' 2
    $plan = Prepare $case
    $path = Join-Path $project $case.entries[1].target.path
    $held = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try { $r = Apply $plan }
    finally { $held.Dispose() }
    Check ($r.error -like '*FILE_LOCK_FAILED*' -and $r.data.deletedCount -eq 0) 'all-target preflight before first delete'
    Assert-TargetsPresent $case
    $r = Apply $plan
    Check ($r.error -like '*PLAN_ALREADY_ATTEMPTED*') 'failed execution cannot be silently retried'

    $case = New-Case 'occupied-prepare'
    $path = Join-Path $project $case.entries[0].target.path
    $held = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try { $r = Invoke-Entry @{ PrepareManifest = $case.review } }
    finally { $held.Dispose() }
    Check ($r.error -like '*FILE_LOCK_FAILED*' -and $r.data.deletedCount -eq 0) 'prepare rejects occupied target'

    $case = New-Case 'hardlink'
    $path = Join-Path $project $case.entries[0].target.path
    $null = New-Item -ItemType HardLink -Path (Join-Path $case.directory 'retained-hardlink.txt') -Target $path
    $r = Invoke-Entry @{ PrepareManifest = $case.review }
    Check ($r.error -like '*TARGET_HARDLINK*' -and $r.data.deletedCount -eq 0) 'hardlinked target rejected'
    Assert-TargetsPresent $case

    $case = New-Case 'identity-replacement'
    $plan = Prepare $case
    $path = Join-Path $project $case.entries[0].target.path
    $saved = Join-Path $case.directory 'retained-original.txt'
    # Intentional synthetic replacement, not cleanup; both files are retained.
    Assert-SyntheticMove $path $saved
    [IO.File]::Move($path, $saved)
    [IO.File]::WriteAllBytes($path, [IO.File]::ReadAllBytes($saved))
    $r = Apply $plan
    Check ($r.error -like '*LOCKED_IDENTITY_MISMATCH*' -and $r.data.deletedCount -eq 0) 'same bytes at new file ID rejected'
    Assert-TargetsPresent $case

    $case = New-Case 'pinned-ancestor'
    $guard = [PruneLocal.LeaseSet]::new($project)
    $moved = $false
    $case.movedDirectory = $case.directory + '-replacement'
    try {
        $guard.PinDirectory($case.directory)
        Assert-SyntheticMove $case.directory $case.movedDirectory
        try { [IO.Directory]::Move($case.directory, $case.movedDirectory); $moved = $true } catch {}
    } finally { $guard.Dispose() }
    Check (-not $moved -and (Test-Path -LiteralPath $case.directory)) 'held ancestor cannot be renamed'

    $case = New-Case 'changed-ancestor'
    $plan = Prepare $case
    $case.movedDirectory = $case.directory + '-prior'
    Assert-SyntheticMove $case.directory $case.movedDirectory
    [IO.Directory]::Move($case.directory, $case.movedDirectory)
    $null = New-Item -ItemType Directory -Path $case.directory
    foreach ($file in Get-ChildItem -LiteralPath $case.movedDirectory -File) {
        $destination = Join-Path $case.directory $file.Name
        Assert-SyntheticMove $file.FullName $destination
        [IO.File]::Move($file.FullName, $destination)
    }
    $r = Apply $plan
    Check ($r.error -like '*PLAN_ANCESTOR_CHANGED*' -and $r.data.deletedCount -eq 0) 'unchanged files under replaced ancestor rejected'
    Assert-TargetsPresent $case

    $case = New-Case 'junction-ancestor'
    $case.movedDirectory = $case.directory + '-original'
    Assert-SyntheticMove $case.directory $case.movedDirectory
    [IO.Directory]::Move($case.directory, $case.movedDirectory)
    $null = New-Item -ItemType Junction -Path $case.directory -Target $case.movedDirectory
    $r = Invoke-Entry @{ PrepareManifest = $case.review }
    Check ($r.error -like '*EVIDENCE_NOT_MATCHED*' -and $r.data.deletedCount -eq 0) 'junction ancestor excluded'
    $guard = [PruneLocal.LeaseSet]::new($project)
    $rejected = $false
    try { try { $guard.PinDirectory($case.directory) } catch { $rejected = $true } }
    finally { $guard.Dispose() }
    Check $rejected 'native ancestor lease also rejects junction'

    $case = New-Case 'changed-dependency'
    $plan = Prepare $case
    [IO.File]::AppendAllText((Join-Path $case.directory 'result.json'), ' ')
    $r = Apply $plan
    Check ($r.error -like '*EVIDENCE_NOT_MATCHED*' -and $r.data.deletedCount -eq 0) 'changed retained proof rejected'

    $case = New-Case 'active-use'
    $review = Get-Content -LiteralPath $case.review -Raw | ConvertFrom-Json -AsHashtable
    $review.entries[0].currentUse = 'ACTIVE_INPUT'
    Save-Json $case.review $review
    $r = Invoke-Entry @{ PrepareManifest = $case.review }
    Check ($r.error -like '*PER_FILE_USE_REVIEW_REQUIRED*') 'active input cannot be approved'

    $case = New-Case 'unknown-provenance'
    $m = Get-Content -LiteralPath $case.manifest -Raw | ConvertFrom-Json -AsHashtable
    $m.entries[0].provenance.kind = 'extension-is-not-proof'
    Save-Json $case.manifest $m
    $review = Get-Content -LiteralPath $case.review -Raw | ConvertFrom-Json -AsHashtable
    $review.admission = Identity $case.manifest
    Save-Json $case.review $review
    $r = Invoke-Entry @{ PrepareManifest = $case.review }
    Check ($r.error -like '*EVIDENCE_NOT_MATCHED*') 'extension and self-report are not provenance'

    $old = Join-Path $Output 'old-plan.json'
    Save-Json $old @{ schema = 2; candidates = @() }
    $r = Invoke-Entry @{ ApplyPlan = $old; ApprovePlanSha256 = (Get-FileHash -LiteralPath $old).Hash; ConfirmQuiescent = $true }
    Check ($r.error -and $r.data.deletedCount -eq 0) 'legacy schema with confirmation still rejected'
    $r = Invoke-Entry @{ PrepareManifest = '../outside.json' }
    Check ($r.error -and $r.data.deletedCount -eq 0) 'outside path rejected'
    $r = Invoke-Entry @{ PrepareManifest = $case.review; Before = '2026-10-12' }
    Check ($r.error -like '*PARAMETER_CONFLICT*') 'mixed inventory/execution mode rejected'

    $case = New-GeneratedCase 'new-run'
    $plan = Prepare $case
    $r = Apply $plan
    Check (-not $r.error -and $r.data.status -eq 'APPLIED' -and $r.data.deletedCount -eq 3) 'new source/executable/log outputs retired through sole entry'
    Check ((Test-Path -LiteralPath (Join-Path $case.directory 'run-start.json')) -and
        (Test-Path -LiteralPath (Join-Path $case.directory 'run-completed.json'))) 'start/completion receipts preserved'
    . (Join-Path $project 'tools/prune_local_outputs.ps1')
    $rejected = $false
    try { $null = Start-PruneOutputRun $case.directory $PSCommandPath @('Handwritten.cs') } catch { $rejected = $true }
    Check $rejected 'recorder cannot adopt an existing output directory'
    $case = New-GeneratedCase 'failed-run' $true 'FAIL'
    $plan = Prepare $case
    $r = Apply $plan
    Check (-not $r.error -and $r.data.deletedCount -eq 3) 'failed run may retire regenerable outputs without rewriting failure'
    $completion = Get-Content -LiteralPath (Join-Path $case.directory 'run-completed.json') -Raw | ConvertFrom-Json
    Check ($completion.outcome -eq 'FAIL') 'failed outcome retained verbatim'
    $case = New-GeneratedCase 'unfinished-run' $false
    $r = Invoke-Entry @{ PrepareManifest = $case.review }
    Check ($r.error -like '*EVIDENCE_NOT_MATCHED*' -and $r.data.deletedCount -eq 0) 'unfinished generated run rejected'
    Assert-TargetsPresent $case
    $case = New-GeneratedCase 'changed-generated'
    $path = Join-Path $case.directory 'generated.log'
    [IO.File]::AppendAllText($path, 'changed after completion')
    $r = Invoke-Entry @{ PrepareManifest = $case.review }
    Check ($r.error -like '*EVIDENCE_NOT_MATCHED*' -and $r.data.deletedCount -eq 0) 'changed generated output rejected'
    Test-InterruptedExecution 'BeforeDelete'
    Test-InterruptedExecution 'AfterDelete'
    $nativeHash = (Get-FileHash -LiteralPath (Join-Path $project 'tools/PruneLocalFileLease.cs')).Hash
    Check ([PruneLocal.RuntimeIdentity]::SourceSha256 -ceq $nativeHash) 'loaded native adapter bound to source bytes'
    $rejected = $false
    try { [PruneLocal.RuntimeIdentity]::Bind(('0' * 64)) } catch { $rejected = $true }
    Check ($rejected -and [PruneLocal.RuntimeIdentity]::SourceSha256 -ceq $nativeHash) 'loaded native identity cannot be rebound'
    foreach ($input in $inputs) {
        Check ((Get-FileHash -LiteralPath (Join-Path $project $input.path)).Hash -eq $input.sha256) "source unchanged: $($input.path)"
    }
} catch { $failure = $_.Exception.Message }
finally {
    $roots = @($Output) + @($cases | ForEach-Object { $_.directory; if ($_.movedDirectory) { $_.movedDirectory } }) +
        @($receipts | ForEach-Object { if ($_.result.result) { Split-Path $_.result.result -Parent } })
    $measurement = @($roots | Select-Object -Unique | ForEach-Object {
        if (Test-Path -LiteralPath $_) {
            if ((Get-Item -LiteralPath $_ -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                @{ path = $_; count = 0; bytes = 0L; skipped = 'SYNTHETIC_REPARSE_NOT_FOLLOWED' }
            } else {
                $files = @(Get-ChildItem -LiteralPath $_ -File -Force -Recurse)
                @{ path = $_; count = $files.Count; bytes = [long](($files | Measure-Object Length -Sum).Sum) }
            }
        }
    })
    $result = [ordered]@{ status = $(if ($failure) { 'FAIL' } else { 'PASS' }); error = $failure
        checks = $checks.ToArray(); inputs = $inputs; cases = $cases.ToArray(); receipts = $receipts.ToArray(); interrupted = $interrupted.ToArray()
        scope = 'Synthetic files, real Windows leases and sole entry point. No game execution or legacy policy-denied target retry.'
        cleanup = @{ status = 'RETAINED_EXECUTION_REGRESSION_INPUTS'; measurement = $measurement
            note = 'Only successful synthetic targets were deleted through prune_local.ps1. Tiny negative fixtures and journals are retained; no directories deleted.' } }
    Save-Json (Join-Path $Output 'result.json') $result
}
@{ status = $result.status; checks = $checks.Count; error = $failure; output = $Output } | ConvertTo-Json
if ($failure) { throw $failure }
