# Called only by prune_local.ps1. Read-only admission is never an execution plan.
function Initialize-PruneExecution {
    $path = Join-Path $PSScriptRoot 'PruneLocalFileLease.cs'
    $source = [IO.File]::ReadAllBytes($path)
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($source))
    if (-not ('PruneLocal.LeaseSet' -as [type])) {
        Add-Type -TypeDefinition ([Text.UTF8Encoding]::new($false, $true).GetString($source))
        [PruneLocal.RuntimeIdentity]::Bind($hash)
    } elseif (-not ('PruneLocal.RuntimeIdentity' -as [type]) -or
        [PruneLocal.RuntimeIdentity]::SourceSha256 -cne $hash) {
        throw 'LOADED_NATIVE_SOURCE_CHANGED_START_NEW_PROCESS'
    }
    if ((Get-FileHash -LiteralPath $path).Hash -cne $hash) { throw 'NATIVE_SOURCE_CHANGED_DURING_LOAD' }
}

function Write-PruneDurableJson([string]$Path, $Value) {
    $writer = [PruneLocal.Journal]::new($Path)
    try { $writer.Append(($Value | ConvertTo-Json -Depth 24)) }
    finally { $writer.Dispose() }
}

function Add-PruneEvent($Journal, [string]$State, $Data) {
    $Journal.Append(([ordered]@{ utc = [datetime]::UtcNow.ToString('o'); state = $State; data = $Data } |
        ConvertTo-Json -Depth 24 -Compress))
}

function Convert-PruneFileIdentity($Identity, [string]$Project) {
    return [ordered]@{
        path = [IO.Path]::GetRelativePath($Project, $Identity.Path).Replace('\', '/')
        bytes = $Identity.Bytes; sha256 = $Identity.Sha256; fileId = $Identity.FileId
        created = $Identity.Created; links = $Identity.Links; attributes = $Identity.Attributes
    }
}

function Assert-PruneLeaseIdentity($Actual, $Expected, [bool]$IncludeFileId = $true) {
    if ($Actual.Bytes -ne $Expected.bytes -or $Actual.Sha256 -cne $Expected.sha256.ToUpperInvariant() -or
        ($IncludeFileId -and ($Actual.FileId -cne $Expected.fileId -or
            $Actual.Created -ne $Expected.created -or $Actual.Links -ne $Expected.links -or
            $Actual.Attributes -ne $Expected.attributes))) { throw 'LOCKED_IDENTITY_MISMATCH' }
}

function Read-PruneExecutionInput([string]$Path, [string]$Project) {
    if (-not $Path) { throw 'EXECUTION_INPUT_REQUIRED' }
    $full = if ([IO.Path]::IsPathFullyQualified($Path)) { [IO.Path]::GetFullPath($Path) }
        else { Get-PruneLiteralPath $Path $Project }
    $relative = [IO.Path]::GetRelativePath($Project, $full).Replace('\', '/')
    $null = Get-PruneLiteralPath $relative $Project
    if ($relative -cnotmatch '^(local/|tools/|docs/current/)') { throw 'EXECUTION_INPUT_SCOPE' }
    return Read-PruneFile $full $Project 262144
}

function Resolve-PruneExecutionReview([string]$Path, [string]$Project, [string]$GitRoot) {
    $file = Read-PruneExecutionInput $Path $Project
    $review = Read-PruneJson $file.data
    Assert-PruneKeys $review @('schema', 'admission', 'reviewer', 'issue', 'reviewedAtUtc', 'entries')
    if ($review.schema -cne 'prune-execution-review-v1' -or
        $review.reviewer -isnot [string] -or [string]::IsNullOrWhiteSpace($review.reviewer) -or
        $review.issue -cne 'http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/20') { throw 'EXECUTION_REVIEW_REQUIRED' }
    $reviewed = [datetimeoffset]::MinValue
    if ($review.reviewedAtUtc -isnot [string] -or
        -not [datetimeoffset]::TryParse($review.reviewedAtUtc, [ref]$reviewed) -or
        $reviewed -gt [datetimeoffset]::UtcNow.AddMinutes(1) -or
        $reviewed -lt [datetimeoffset]::UtcNow.AddHours(-24)) { throw 'REVIEW_TIME_INVALID_OR_EXPIRED' }
    $admissionFile = Read-PruneIdentity $review.admission $Project
    $admission = Invoke-PruneAdmission -ManifestPath $admissionFile.path -Project $Project -GitRoot $GitRoot
    if ($admission.status -cne 'REVIEW_ONLY' -or $admission.matchedCount -lt 1) {
        throw "EVIDENCE_NOT_MATCHED: $($admission.reason) $(
            ($admission.entries | ForEach-Object { $_.reason }) -join ',')"
    }
    if ($review.entries -isnot [array] -or $review.entries.Count -ne $admission.entries.Count) {
        throw 'PER_FILE_USE_REVIEW_REQUIRED'
    }
    $uses = @{}
    foreach ($use in $review.entries) {
        Assert-PruneKeys $use @('id', 'currentUse', 'producerStopped', 'regenerable', 'reason', 'consumerReview')
        if ($use.id -isnot [string] -or $uses.ContainsKey($use.id) -or
            $use.currentUse -cne 'NONE' -or $use.producerStopped -isnot [bool] -or -not $use.producerStopped -or
            $use.regenerable -isnot [bool] -or -not $use.regenerable -or
            $use.reason -isnot [string] -or $use.reason.Length -lt 10 -or $use.reason.Length -gt 2048 -or
            $use.consumerReview -isnot [string] -or $use.consumerReview.Length -lt 10 -or
            $use.consumerReview.Length -gt 2048) { throw 'PER_FILE_USE_REVIEW_REQUIRED' }
        $uses[$use.id] = $use
    }
    foreach ($entry in $admission.entries) {
        if (-not $uses.ContainsKey($entry.id)) { throw 'REVIEW_ENTRY_MISMATCH' }
        if ([IO.Path]::GetExtension($entry.target.path) -cnotin @('.cs', '.log', '.exe')) {
            throw 'TARGET_EXTENSION_EXCLUDED'
        }
    }
    return @{ file = $file; review = $review; admissionFile = $admissionFile; admission = $admission }
}

function Get-PruneExecutionDependencies($Resolved, [string]$GitRoot) {
    $dependencies = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in @($Resolved.file, $Resolved.admissionFile, $Resolved.admission.policy)) {
        $dependencies[$file.path] = $file
    }
    foreach ($name in @('prune_local.ps1', 'prune_local_admission.ps1', 'prune_local_execution.ps1',
        'PruneLocalFileLease.cs', 'prune_local_policy.json', 'prune_local_outputs.ps1')) {
        $file = Read-PruneFile (Join-Path $GitRoot "tools/$name") $GitRoot
        $dependencies[$file.path] = $file
    }
    foreach ($entry in $Resolved.admission.entries) {
        foreach ($key in @('retained', 'generator', 'source', 'recorder')) {
            if ($entry.Contains($key)) { $dependencies[$entry[$key].path] = $entry[$key] }
        }
    }
    return @($dependencies.Values | Sort-Object path)
}

function Assert-PruneSelectedProcesses($Admission, [string]$Project) {
    $matches = [Collections.Generic.List[object]]::new()
    $unknown = 0
    if ($Admission.Contains('producers')) {
        foreach ($producer in $Admission.producers) {
            if ($producer.pid -eq $PID) { continue }
            $live = Get-Process -Id $producer.pid -ErrorAction SilentlyContinue
            if ($live -and $live.StartTime.ToUniversalTime().ToString('o') -ceq $producer.startedUtc) {
                throw "RECORDED_PRODUCER_PROCESS_LIVE: $($producer.pid)"
            }
        }
    }
    foreach ($process in Get-CimInstance Win32_Process -ErrorAction Stop) {
        if ($process.ProcessId -eq $PID) { continue }
        if (-not $process.CommandLine -or -not $process.ExecutablePath) { $unknown++ }
        $text = "$($process.ExecutablePath) $($process.CommandLine)".Replace('/', '\')
        foreach ($scope in $Admission.scopes) {
            $absolute = (Join-Path $Project $scope).Replace('/', '\')
            $relative = $scope.Replace('/', '\')
            if ($text.IndexOf($absolute, [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
                $text.IndexOf($relative, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                $matches.Add(@{ pid = $process.ProcessId; name = $process.Name }); break
            }
        }
    }
    if ($matches.Count) { throw ('SELECTED_SCOPE_PROCESS_LIVE: ' + ($matches | ConvertTo-Json -Compress)) }
    return @{ status = 'NO_VISIBLE_SELECTED_SCOPE_PROCESS'; unknown = $unknown
        limitation = 'Diagnostic only. Per-file use review and held exclusive file/ancestor handles are required.' }
}

function New-PruneExecutionPlan([string]$ReviewPath, [string]$Project, [string]$GitRoot,
    [string]$Receipt, [Collections.IDictionary]$Result) {
    $resolved = Resolve-PruneExecutionReview $ReviewPath $Project $GitRoot
    $guard = [PruneLocal.LeaseSet]::new($Project)
    try {
        $guard.PinDirectory($Receipt)
        $dependencies = [Collections.Generic.List[object]]::new()
        foreach ($dependency in Get-PruneExecutionDependencies $resolved $GitRoot) {
            $lease = $guard.Open($dependency.path, $false, $false)
            $identity = $lease.Snapshot()
            Assert-PruneLeaseIdentity $identity $dependency $false
            $dependencies.Add((Convert-PruneFileIdentity $identity $Project))
        }
        $targets = [Collections.Generic.List[object]]::new()
        $fileIds = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($entry in $resolved.admission.entries) {
            $lease = $guard.Open($entry.target.path, $true, $false)
            $identity = $lease.Snapshot()
            Assert-PruneLeaseIdentity $identity $entry.target $false
            if ($identity.Links -ne 1 -or -not $fileIds.Add($identity.FileId)) { throw 'TARGET_FILE_ID_ALIAS' }
            $target = Convert-PruneFileIdentity $identity $Project
            $target.id = $entry.id
            $targets.Add($target)
        }
        $targetBytes = 0L
        foreach ($target in $targets) { $targetBytes += $target.bytes }
        $processes = Assert-PruneSelectedProcesses $resolved.admission $Project
        $plan = [ordered]@{
            schema = 3; kind = 'PRUNE_LOCKED_FILES_V1'; status = 'PREPARED_NOT_APPLIED'
            project = $Project; createdAtUtc = [datetime]::UtcNow.ToString('o')
            expiresAtUtc = [datetime]::UtcNow.AddHours(1).ToString('o')
            review = [IO.Path]::GetRelativePath($Project, $resolved.file.path).Replace('\', '/')
            count = $targets.Count; logicalBytes = $targetBytes
            targets = $targets.ToArray(); dependencies = $dependencies.ToArray()
            directories = @($guard.DirectoryIdentities() | ForEach-Object {
                @{ path = $_.Path; fileId = $_.FileId; created = $_.Created }
            })
            processObservation = $processes
            confirmation = 'Exact plan SHA256 and ConfirmQuiescent are required; one attempt; no directory deletion.'
        }
        $path = Join-Path $Receipt 'plan.json'
        Write-PruneDurableJson $path $plan
        $Result.schema = 3; $Result.status = 'PREPARED_NOT_APPLIED'
        $Result.plan = $path; $Result.planSha256 = (Get-FileHash -LiteralPath $path).Hash
        $Result.count = $plan.count; $Result.logicalBytes = $plan.logicalBytes
        $Result.beforeCount = $plan.count; $Result.beforeLogicalBytes = $plan.logicalBytes
        $Result.afterCount = $plan.count; $Result.afterLogicalBytes = $plan.logicalBytes
        $Result.applyEnabled = $true
    } finally { $guard.Dispose() }
}

function Read-PruneExecutionPlan([string]$Path, [string]$Project, [string]$ExpectedHash) {
    $file = Read-PruneExecutionInput $Path $Project
    if ($file.sha256 -cne $ExpectedHash.ToUpperInvariant()) { throw 'PLAN_HASH_MISMATCH' }
    $plan = Read-PruneJson $file.data
    Assert-PruneKeys $plan @('schema', 'kind', 'status', 'project', 'createdAtUtc', 'expiresAtUtc',
        'review', 'count', 'logicalBytes', 'targets', 'dependencies', 'directories',
        'processObservation', 'confirmation')
    if ($plan.schema -ne 3 -or $plan.kind -cne 'PRUNE_LOCKED_FILES_V1' -or
        $plan.status -cne 'PREPARED_NOT_APPLIED' -or $plan.project -cne $Project -or
        [IO.Path]::GetFileName($file.path) -cne 'plan.json' -or
        -not $file.path.StartsWith((Join-Path $Project 'local') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'LEGACY_OR_UNRELATED_PLAN_NOT_EXECUTABLE'
    }
    if ($plan.targets -isnot [array] -or $plan.targets.Count -lt 1 -or $plan.targets.Count -gt 16 -or
        $plan.count -ne $plan.targets.Count -or $plan.dependencies -isnot [array] -or
        $plan.dependencies.Count -gt 128 -or $plan.directories -isnot [array] -or
        $plan.directories.Count -gt 128) { throw 'PLAN_LIMIT_OR_COUNT' }
    $expires = [datetimeoffset]::MinValue
    if (-not [datetimeoffset]::TryParse([string]$plan.expiresAtUtc, [ref]$expires) -or
        $expires -lt [datetimeoffset]::UtcNow -or $expires -gt [datetimeoffset]::UtcNow.AddHours(1)) {
        throw 'PLAN_EXPIRED_OR_INVALID'
    }
    return @{ file = $file; plan = $plan }
}

function Invoke-PruneExecutionApply([string]$PlanPath, [string]$PlanHash, [string]$Project,
    [string]$GitRoot, [string]$Receipt, [Collections.IDictionary]$Result) {
    $loaded = Read-PruneExecutionPlan $PlanPath $Project $PlanHash
    $plan = $loaded.plan
    $guard = [PruneLocal.LeaseSet]::new($Project)
    $journal = $null
    $inFlight = $null
    try {
        $guard.PinDirectory($Receipt)
        $planLease = $guard.Open($loaded.file.path, $false, $false)
        Assert-PruneLeaseIdentity ($planLease.Snapshot()) $loaded.file $false
        $claimPath = Join-Path (Split-Path $loaded.file.path -Parent) 'apply-claim.jsonl'
        if (Test-Path -LiteralPath $claimPath) { throw 'PLAN_ALREADY_ATTEMPTED_INSPECT_REQUIRED' }
        $journal = [PruneLocal.Journal]::new($claimPath)
        $Result.schema = 3; $Result.journal = $claimPath
        Add-PruneEvent $journal 'CLAIM' @{ planSha256 = $PlanHash; pid = $PID
            processStartedUtc = (Get-Process -Id $PID).StartTime.ToUniversalTime().ToString('o'); receipt = $Receipt }
        $resolved = Resolve-PruneExecutionReview (Join-Path $Project $plan.review) $Project $GitRoot
        $expectedDependencies = @(Get-PruneExecutionDependencies $resolved $GitRoot)
        if ($expectedDependencies.Count -ne $plan.dependencies.Count) { throw 'PLAN_DEPENDENCY_SET_CHANGED' }
        foreach ($dependency in $plan.dependencies) {
            Assert-PruneKeys $dependency @('path', 'bytes', 'sha256', 'fileId', 'created', 'links', 'attributes')
            $full = Get-PruneLiteralPath $dependency.path $Project
            $expected = @($expectedDependencies | Where-Object path -CEQ $full)
            if ($expected.Count -ne 1) { throw 'PLAN_DEPENDENCY_SET_CHANGED' }
            $lease = $guard.Open($full, $false, $false)
            $identity = $lease.Snapshot()
            Assert-PruneLeaseIdentity $identity $dependency
            Assert-PruneLeaseIdentity $identity $expected[0] $false
        }
        $leases = [Collections.Generic.List[object]]::new()
        $fileIds = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $ids = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        if ($resolved.admission.entries.Count -ne $plan.targets.Count) { throw 'PLAN_TARGET_SET_CHANGED' }
        $totalBytes = 0L
        foreach ($target in $plan.targets) {
            Assert-PruneKeys $target @('path', 'bytes', 'sha256', 'fileId', 'created', 'links', 'attributes', 'id')
            if (-not $ids.Add($target.id)) { throw 'PLAN_TARGET_ID_DUPLICATE' }
            $expected = @($resolved.admission.entries | Where-Object id -CEQ $target.id)
            $full = Get-PruneLiteralPath $target.path $Project
            if ($expected.Count -ne 1 -or $expected[0].target.path -cne $full) { throw 'PLAN_TARGET_SET_CHANGED' }
            $lease = $guard.Open($full, $true, $true)
            $identity = $lease.Snapshot()
            Assert-PruneLeaseIdentity $identity $target
            Assert-PruneLeaseIdentity $identity $expected[0].target $false
            if ($identity.Links -ne 1 -or -not $fileIds.Add($identity.FileId)) { throw 'TARGET_FILE_ID_ALIAS' }
            $leases.Add(@{ target = $target; lease = $lease })
            $totalBytes += $identity.Bytes
        }
        if ($totalBytes -ne $plan.logicalBytes) { throw 'PLAN_BYTES_CHANGED' }
        $currentDirectories = @($guard.DirectoryIdentities())
        foreach ($directory in $plan.directories) {
            Assert-PruneKeys $directory @('path', 'fileId', 'created')
            $actual = @($currentDirectories | Where-Object Path -CEQ $directory.path)
            if ($actual.Count -ne 1 -or $actual[0].FileId -cne $directory.fileId -or
                $actual[0].Created -ne $directory.created) { throw 'PLAN_ANCESTOR_CHANGED' }
        }
        $Result.processObservation = Assert-PruneSelectedProcesses $resolved.admission $Project
        $Result.beforeCount = $plan.count; $Result.beforeLogicalBytes = $totalBytes
        $Result.afterCount = $plan.count; $Result.afterLogicalBytes = $totalBytes
        $drive = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($Project))
        $Result.volumeFreeBefore = $drive.AvailableFreeSpace
        $Result.entries = [Collections.Generic.List[object]]::new()
        Add-PruneEvent $journal 'PREFLIGHT_COMPLETE' @{ count = $plan.count; logicalBytes = $totalBytes }
        foreach ($item in $leases) {
            $target = $item.target
            Add-PruneEvent $journal 'DELETE_INTENT' $target
            $inFlight = $target
            $item.lease.DeleteVerified($target.fileId, $target.created, $target.bytes, $target.sha256)
            $Result.deletedCount++
            $Result.deletedLogicalBytes += $target.bytes
            $Result.afterCount--; $Result.afterLogicalBytes -= $target.bytes
            $Result.entries.Add(@{ id = $target.id; path = $target.path; bytes = $target.bytes; status = 'DELETED_VERIFIED' })
            $inFlight = $null
            Add-PruneEvent $journal 'DELETED_VERIFIED' $target
        }
        $Result.volumeFreeAfter = $drive.AvailableFreeSpace
        $Result.observedVolumeFreeDelta = $Result.volumeFreeAfter - $Result.volumeFreeBefore
        $Result.status = 'APPLIED'
        $Result.applyEnabled = $true
        $Result.approvedToDelete = $true
        Add-PruneEvent $journal 'COMPLETE' @{ deletedCount = $Result.deletedCount; deletedLogicalBytes = $Result.deletedLogicalBytes }
    } catch {
        if ($Result.deletedCount -gt 0) { $Result.status = 'PARTIAL_FAILURE' }
        if ($inFlight) {
            $Result.status = 'INDETERMINATE'
            $Result.unconfirmedTarget = $inFlight.path
            $Result.afterCount = $null; $Result.afterLogicalBytes = $null
        }
        if ($journal) {
            try { Add-PruneEvent $journal 'STOPPED' @{ error = $_.Exception.Message
                deletedCount = $Result.deletedCount; deletedLogicalBytes = $Result.deletedLogicalBytes } }
            catch { $Result.journalError = 'JOURNAL_WRITE_FAILED_NO_RETRY' }
        }
        throw
    } finally {
        if ($journal) { $journal.Dispose() }
        $guard.Dispose()
    }
}

function Get-PruneExecutionAttempt([string]$PlanPath, [string]$Project, [Collections.IDictionary]$Result) {
    $file = Read-PruneExecutionInput $PlanPath $Project
    $plan = Read-PruneJson $file.data
    if ($plan.schema -ne 3 -or $plan.kind -cne 'PRUNE_LOCKED_FILES_V1' -or $plan.project -cne $Project -or
        [IO.Path]::GetFileName($file.path) -cne 'plan.json') { throw 'NOT_AN_EXECUTION_PLAN' }
    $path = Join-Path (Split-Path $file.path -Parent) 'apply-claim.jsonl'
    $Result.schema = 3; $Result.status = 'NOT_ATTEMPTED'; $Result.journal = $path
    if (-not (Test-Path -LiteralPath $path)) { return }
    $journal = Read-PruneFile $path $Project
    $events = [Collections.Generic.List[object]]::new()
    foreach ($line in [Text.UTF8Encoding]::new($false, $true).GetString($journal.data).Split("`n")) {
        if ($line.Trim().Length) { $events.Add((Read-PruneJson ([Text.Encoding]::UTF8.GetBytes($line)))) }
    }
    if ($events.Count -lt 1 -or $events[0].state -cne 'CLAIM' -or
        $events[0].data.planSha256 -cne $file.sha256) { throw 'ATTEMPT_JOURNAL_INVALID' }
    $Result.events = $events.ToArray()
    $Result.status = 'ATTEMPT_REQUIRES_REVIEW'
    $claim = $events[0].data
    $process = Get-Process -Id $claim.pid -ErrorAction SilentlyContinue
    $live = $process -and $process.StartTime.ToUniversalTime().ToString('o') -ceq $claim.processStartedUtc
    $Result.ownerProcessLive = [bool]$live
    if ($events[$events.Count - 1].state -ceq 'COMPLETE') { $Result.status = 'ATTEMPT_COMPLETED' }
    elseif ($live -and $events[$events.Count - 1].state -cne 'STOPPED') { $Result.status = 'ATTEMPT_PROCESS_LIVE' }
    $Result.limitation = 'Read-only journal inspection. Missing per-file completion is not proof of deletion or permission to retry.'
}
