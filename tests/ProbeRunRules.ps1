# Fail closed after the verified native Analytics writes in real-play-20261002-112702-555.
# Managed SaveManager/platform patches do not isolate native startup storage.
# There is deliberately no flag, environment switch or claimed receipt to bypass
# this block. Replace it only with a reviewed startup-before-first-write boundary.
function Assert-ProbeNativeStorageLaunch {
    param([bool]$LaunchRequested, [switch]$StorageIsolationWaived)
    if ($LaunchRequested) {
        if ($StorageIsolationWaived) {
            Write-Output ('NATIVE_STORAGE_ISOLATION_WAIVED: explicit -StorageIsolationWaived; native Analytics still writes the formal persistent directory. Authorization: docs/current/NATIVE_TEST_AUTHORIZATION.md. nativeStorageIsolationVerified=false')
            return
        }
        throw 'NATIVE_STORAGE_ISOLATION_UNVERIFIED: native Analytics still uses the formal persistent directory; gameplay and startup probes remain blocked.'
    }
}

function Get-ProbeCaptureFailure {
    param([string]$Role, [string]$ErrorPath)
    $stream = $null
    $reader = $null
    try {
        # Redirected output can remain open briefly after HasExited becomes true.
        $stream = [IO.File]::Open($ErrorPath, [IO.FileMode]::Open, [IO.FileAccess]::Read,
            ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
        $reader = [IO.StreamReader]::new($stream)
        $detail = $reader.ReadToEnd().Trim()
        if ([string]::IsNullOrWhiteSpace($detail)) { $detail = 'capture stderr empty' }
    } catch {
        $detail = "capture stderr unavailable: $($_.Exception.Message)"
    } finally {
        if ($null -ne $reader) { $reader.Dispose() }
        elseif ($null -ne $stream) { $stream.Dispose() }
    }
    return "DESKTOP_CAPTURE_FAILED ${Role}: $detail"
}

function Get-ProbeRunFailure {
    param(
        [int]$ExitCode,
        [string]$DoneText,
        [string]$PlayerLog,
        [string]$GenerationLog,
        [string[]]$ExpectedLabels,
        [bool]$ReportedIssues,
        [bool]$StartupOnly,
        [bool]$ProcessExited,
        [bool]$FaultCheckCompleted,
        [bool]$TimedOut,
        [bool]$Unresponsive,
        [bool]$OperatingSystemFault
    )
    if ($TimedOut) { return 'TIMEOUT' }
    if ($Unresponsive) { return 'UNRESPONSIVE' }
    if ($OperatingSystemFault) { return 'WINDOWS_APPLICATION_FAULT' }
    if (-not $ProcessExited) { return 'PROCESS_EXIT_NOT_OBSERVED' }
    if ($ExitCode -ne 0) { return "EXIT_CODE_$ExitCode" }
    if (-not $FaultCheckCompleted) { return 'WINDOWS_FAULT_CHECK_INCOMPLETE' }
    if ([string]::IsNullOrWhiteSpace($PlayerLog)) { return 'PLAYER_LOG_MISSING_OR_EMPTY' }
    if ($PlayerLog -match '(?im)^\s*(?:\[[^\r\n]*\]\s*)*(?:[\w.+`]+Exception(?:\s*:|\s*$)|Crash!!!|Native Crash Reporting|Fatal error)') {
        return 'RUNTIME_EXCEPTION_OR_CRASH'
    }
    $done = $DoneText.Trim()
    if ($done -cnotmatch '^PASS(?: [^\r\n]+)?$') { return 'PROBE_INCOMPLETE_OR_FAILED' }
    if ([string]::IsNullOrWhiteSpace($GenerationLog)) { return 'GENERATION_EVIDENCE_MISSING' }
    $lines = @($GenerationLog.Trim() -split '\r?\n')
    if ($lines[-1] -cne $done) { return 'PROBE_COMPLETION_MISMATCH' }
    if ($GenerationLog -match '(?m)^(?:FAIL(?:\s|$)|CHECK False(?:\s|$))') { return 'PROBE_CHECK_FAILED' }
    if ($StartupOnly) {
        if ($done -cne 'PASS startup probe completed' -or
            @($lines | Where-Object { $_ -ceq 'CHECK True isolated native main menu ready' }).Count -ne 1) {
            return 'STARTUP_EVIDENCE_INCOMPLETE'
        }
    } elseif ($ReportedIssues) {
        if ($done -cnotmatch '^PASS ([1-9][0-9]*) reported-issue runtime checks$') {
            return 'PROBE_CHECK_COUNT_MISMATCH'
        }
        $expectedChecks = [int]$Matches[1]
        if (@($lines | Where-Object { $_ -cmatch '^CHECK True .+' }).Count -ne $expectedChecks) {
            return 'PROBE_CHECK_COUNT_MISMATCH'
        }
    } else {
        if ($done -cne 'PASS generation probe completed' -or -not $ExpectedLabels.Count) {
            return 'GENERATION_RESULTS_INCOMPLETE'
        }
        foreach ($label in $ExpectedLabels) {
            $pattern = '^' + [regex]::Escape($label) + '\tRESULT\t[0-9A-F]{8}\trooms=[1-9][0-9]*\treads=[0-9]+\tyields=[0-9]+$'
            if (@($lines | Where-Object { $_ -cmatch $pattern }).Count -ne 1) {
                return 'GENERATION_RESULTS_INCOMPLETE'
            }
        }
    }
    return ''
}

# #241 read-only frame-stall gate. The fixture writes safety-heartbeat.log from its own
# main-thread hook every second; a stale file means that hook stopped. A heartbeat older than
# the process start belongs to a pre-restart process (host-resume/reconnect restart the same
# role directory) and is treated as absent. Returns '' when healthy, otherwise one named
# failure string:
#   'SAFETY_HEARTBEAT_TIMEOUT role=... heartbeatStale=..s frame=.. lastProbe="..." window=...'
#   '<MissingCode> role=... startedAgo=..s ...'  (default MissingCode=SAFETY_NO_HEARTBEAT)
# -Now exists only so offline tests can pin the clock; production callers omit it.
function Get-ProbeFrameStallFailure {
    param(
        [Parameter(Mandatory)][string]$Runtime,
        [string]$Role = 'A',
        [string]$HeartbeatName = 'safety-heartbeat.log',
        [int]$StaleSeconds = 90,
        [datetime]$StartedAt = [datetime]::MinValue,
        [int]$StartupGraceSeconds = 30,
        [string]$LogName = 'result.log',
        [string]$FrameTimesName = '',
        [string]$MissingCode = 'SAFETY_NO_HEARTBEAT',
        [object]$WindowState = $null,
        [datetime]$Now = [datetime]::UtcNow
    )
    $utcNow = $Now.ToUniversalTime()
    $heartbeat = Join-Path $Runtime $HeartbeatName
    $window = ''
    if ($null -ne $WindowState) { $window = ' window=' + ($WindowState | ConvertTo-Json -Compress) }
    $lastProbe = ''
    $log = Join-Path $Runtime $LogName
    if (Test-Path -LiteralPath $log) {
        $last = @(Get-Content -LiteralPath $log -ErrorAction SilentlyContinue |
            Where-Object { $_ -and $_ -notlike 'FOCUS*' } | Select-Object -Last 1)[0]
        if ($last) { $lastProbe = ' lastProbe="' + $last.Substring(0, [Math]::Min($last.Length, 200)) + '"' }
    }
    $frameTimes = ''
    if ($FrameTimesName) {
        $times = Join-Path $Runtime $FrameTimesName
        if (Test-Path -LiteralPath $times) {
            $tail = @(Get-Content -LiteralPath $times -Tail 2 -ErrorAction SilentlyContinue)
            if ($tail.Count -ge 2) { $frameTimes = ' lastFrameSeconds=' + $tail[0] + ' lastFrameDeltaMs=' + $tail[1] }
        }
    }
    $hasStart = $StartedAt -ne [datetime]::MinValue
    $present = Test-Path -LiteralPath $heartbeat
    if ($present) {
        $item = Get-Item -LiteralPath $heartbeat
        $recent = (-not $hasStart) -or ($item.LastWriteTimeUtc -ge $StartedAt.ToUniversalTime())
        if ($recent) {
            $age = ($utcNow - $item.LastWriteTimeUtc).TotalSeconds
            if ($StaleSeconds -ge 0 -and $age -ge $StaleSeconds) {
                $frame = ''
                $line = @(Get-Content -LiteralPath $heartbeat -Tail 1 -ErrorAction SilentlyContinue)[0]
                if ($line) {
                    $cells = ($line + '').Split([char]9)
                    if ($cells.Count -ge 2) { $frame = $cells[1].Trim() } else { $frame = $cells[0].Trim() }
                }
                return ('SAFETY_HEARTBEAT_TIMEOUT role={0} heartbeatStale={1:0.0}s frame={2}{3}{4}{5}' -f $Role, $age, $frame, $lastProbe, $frameTimes, $window)
            }
            return ''
        }
    }
    if ($hasStart) {
        $startedAgo = ($utcNow - $StartedAt.ToUniversalTime()).TotalSeconds
        if ($StartupGraceSeconds -ge 0 -and $startedAgo -lt $StartupGraceSeconds) { return '' }
        return ('{0} role={1} startedAgo={2:0}s{3}{4}' -f $MissingCode, $Role, $startedAgo, $lastProbe, $window)
    }
    return ('{0} role={1}{2}{3}' -f $MissingCode, $Role, $lastProbe, $window)
}

function Get-ProbeIsolationFailure {
    param([string]$Evidence, [string]$Runtime, [string]$Executable, [int]$ProcessId)
    $expected = @{
        pid=[string]$ProcessId; executable=$Executable; bepinex=(Join-Path $Runtime 'BepInEx')
        plugins=(Join-Path $Runtime 'BepInEx\plugins'); config=(Join-Path $Runtime 'BepInEx\config')
        save=(Join-Path $Runtime 'save'); legacy=(Join-Path $Runtime 'save-legacy')
        preloaderSaveRedirect='True'
    }
    $seen = @{}
    foreach ($line in ($Evidence.Trim() -split '\r?\n')) {
        $pair = $line -split "`t", 2
        if ($pair.Count -ne 2 -or $seen.ContainsKey($pair[0])) { return 'ISOLATION_EVIDENCE_INVALID' }
        $seen[$pair[0]] = $pair[1]
    }
    foreach ($key in $expected.Keys) {
        if (-not $seen.ContainsKey($key) -or $seen[$key] -ine $expected[$key]) { return "ISOLATION_MISMATCH_$key" }
    }
    return ''
}

function Test-ProbeApplicationFault {
    param(
        [xml]$EventXml,
        [int]$ProcessId,
        [string]$Executable,
        [datetime]$StartedAt
    )
    # EventID with Qualifiers is an XmlElement, not PowerShell's usual text projection.
    $eventId = $EventXml.SelectSingleNode("/*[local-name()='Event']/*[local-name()='System']/*[local-name()='EventID']")
    if ($null -eq $eventId -or [int]$eventId.InnerText -notin @(1000, 1002)) { return $false }
    $data = @{}
    foreach ($item in $EventXml.Event.EventData.Data) { $data[[string]$item.Name] = $item.InnerText }
    $value = $data['ProcessId']
    if (-not $value) { return $false }
    try {
        $eventProcessId = if ($value -match '^0x') { [Convert]::ToInt64($value.Substring(2), 16) } else { [long]$value }
        $eventTime = [datetime]::Parse([string]$EventXml.Event.System.TimeCreated.SystemTime).ToUniversalTime()
    } catch { return $false }
    if ($eventProcessId -ne $ProcessId -or $eventTime -lt $StartedAt.ToUniversalTime()) { return $false }
    $path = if ($data.ContainsKey('ExeFileName')) { $data['ExeFileName'] } else { $data['AppPath'] }
    if (-not [string]::Equals($path, $Executable, [StringComparison]::OrdinalIgnoreCase)) { return $false }
    # PID reuse must not attribute an earlier process's fault to this run.
    $startValue = $data['StartTime']
    if ($startValue -and $startValue -match '^0x') {
        try {
            $eventStart = [datetime]::FromFileTimeUtc([Convert]::ToInt64($startValue.Substring(2), 16))
        } catch { return $false }
        if ([Math]::Abs(($eventStart - $StartedAt.ToUniversalTime()).TotalMilliseconds) -gt 1) { return $false }
    }
    return $true
}

# Exclusion entries are directory names or relative prefixes under the formal save root:
# separators are normalized, comparisons are case-insensitive, and a single segment (e.g.
# Analytics) matches at any depth because the formal root is above Unity\<profile>.
# An excluded directory is never descended into.
function ConvertTo-ProbeExclusionText {
    param([string]$Path)
    if ([string]::IsNullOrWhiteSpace($Path)) { return '' }
    return $Path.Replace('\','/').Trim().Trim('/')
}

function Test-ProbeExcludedPath {
    param([string]$Path, [string]$Root, [string[]]$ExcludeRelative)
    if ($null -eq $ExcludeRelative -or $ExcludeRelative.Count -eq 0) { return $false }
    $relative = [IO.Path]::GetRelativePath($Root, $Path)
    if ($relative -eq '.' -or [string]::IsNullOrWhiteSpace($relative)) { return $false }
    $relative = $relative.Replace('\','/').Trim('/')
    $segments = $relative -split '/'
    foreach ($prefix in $ExcludeRelative) {
        $normalized = ConvertTo-ProbeExclusionText $prefix
        if (-not $normalized) { continue }
        if ($normalized.Contains('/')) {
            if ([string]::Equals($relative, $normalized, [StringComparison]::OrdinalIgnoreCase) -or
                $relative.StartsWith($normalized + '/', [StringComparison]::OrdinalIgnoreCase)) { return $true }
        } else {
            # A single segment matches that directory name at any depth: the formal root is
            # ...\Enter the Gungeon while Analytics lives at Unity\<profile>\Analytics.
            foreach ($segment in $segments) {
                if ([string]::Equals($segment, $normalized, [StringComparison]::OrdinalIgnoreCase)) { return $true }
            }
        }
    }
    return $false
}

# The safety boundary is the entire formal save tree, not just the Slot files
# copied as isolated test inputs. Do not traverse links outside that boundary.
function Get-ProbeSaveSnapshot {
    param([string]$Directory, [string[]]$ExcludeRelative = @())
    $canonical = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Directory))
    $root = Get-Item -LiteralPath $canonical -Force -ErrorAction Stop
    if (-not $root.PSIsContainer -or ($root.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Formal save root is not an ordinary directory: $Directory"
    }
    $entries = [Collections.Generic.List[object]]::new()
    $pending = [Collections.Generic.Queue[string]]::new()
    $pending.Enqueue($root.FullName)
    while ($pending.Count) {
        $path = $pending.Dequeue()
        if (Test-ProbeExcludedPath -Path $path -Root $root.FullName -ExcludeRelative $ExcludeRelative) { continue }
        $item = Get-Item -LiteralPath $path -Force -ErrorAction Stop
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Formal save tree contains a reparse point: $path"
        }
        $kind = if ($item.PSIsContainer) { 'Directory' } else { 'File' }
        $row = [pscustomobject]@{
            SnapshotVersion=2; Path=$item.FullName; Kind=$kind; Hash=''
            Length=$(if ($item.PSIsContainer) { 0L } else { $item.Length })
            CreationTimeUtcTicks=$item.CreationTimeUtc.Ticks
            LastWriteTimeUtcTicks=$item.LastWriteTimeUtc.Ticks
            Attributes=[long]$item.Attributes
        }
        if ($item.PSIsContainer) {
            # Enumerate one level at a time: reject a link before descending into it.
            foreach ($child in @(Get-ChildItem -LiteralPath $path -Force -ErrorAction Stop)) {
                $pending.Enqueue($child.FullName)
            }
        } else {
            $row.Hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash
        }
        $item.Refresh()
        if (-not $item.Exists -or [long]$item.Attributes -ne $row.Attributes -or
            $item.CreationTimeUtc.Ticks -ne $row.CreationTimeUtcTicks -or
            $item.LastWriteTimeUtc.Ticks -ne $row.LastWriteTimeUtcTicks -or
            (-not $item.PSIsContainer -and $item.Length -ne $row.Length)) {
            throw "Formal save tree changed while taking snapshot: $path"
        }
        $entries.Add($row)
    }
    $entries | Sort-Object Path
}

# Baselines are versioned evidence, not an optional list of hashes. In particular,
# an empty/malformed/legacy baseline must not certify an empty directory as safe.
function ConvertTo-ProbeSaveSnapshotIndex {
    param([object[]]$Entries, [string]$Directory)
    $root = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Directory))
    $prefix = if ([IO.Path]::EndsInDirectorySeparator($root)) { $root } else { $root + [IO.Path]::DirectorySeparatorChar }
    $index = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $Entries) {
        foreach ($field in @('SnapshotVersion','Path','Kind','Hash','Length',
            'CreationTimeUtcTicks','LastWriteTimeUtcTicks','Attributes')) {
            if ($null -eq $entry -or $null -eq $entry.PSObject.Properties[$field]) {
                throw 'Invalid formal save snapshot schema'
            }
        }
        if ($entry.SnapshotVersion -ne 2 -or $entry.Kind -isnot [string] -or
            $entry.Kind -cnotin @('File','Directory') -or $entry.Hash -isnot [string] -or
            $entry.Path -isnot [string] -or -not [IO.Path]::IsPathFullyQualified($entry.Path) -or
            [IO.Path]::GetFullPath($entry.Path) -cne $entry.Path -or
            (-not [string]::Equals($entry.Path,$root,[StringComparison]::OrdinalIgnoreCase) -and
                -not $entry.Path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase))) {
            throw 'Invalid formal save snapshot identity'
        }
        foreach ($field in @('SnapshotVersion','Length','CreationTimeUtcTicks','LastWriteTimeUtcTicks','Attributes')) {
            if (($entry.$field -isnot [int] -and $entry.$field -isnot [long]) -or $entry.$field -lt 0) {
                throw 'Invalid formal save snapshot metadata'
            }
        }
        if ($entry.CreationTimeUtcTicks -gt [datetime]::MaxValue.Ticks -or
            $entry.LastWriteTimeUtcTicks -gt [datetime]::MaxValue.Ticks) {
            throw 'Invalid formal save snapshot timestamp'
        }
        if (($entry.Attributes -band [long][IO.FileAttributes]::ReparsePoint) -ne 0 -or
            ($entry.Kind -ceq 'File' -and ($entry.Hash -cnotmatch '^[0-9A-F]{64}$' -or
                ($entry.Attributes -band [long][IO.FileAttributes]::Directory) -ne 0)) -or
            ($entry.Kind -ceq 'Directory' -and ($entry.Hash -cne '' -or $entry.Length -ne 0 -or
                ($entry.Attributes -band [long][IO.FileAttributes]::Directory) -eq 0))) {
            throw 'Invalid formal save snapshot content'
        }
        if ($index.ContainsKey($entry.Path)) { throw 'Duplicate formal save snapshot path' }
        $index.Add($entry.Path, $entry)
    }
    if (-not $index.ContainsKey($root) -or $index[$root].Kind -cne 'Directory') {
        throw 'Formal save snapshot root is missing'
    }
    foreach ($entry in $Entries) {
        if ([string]::Equals($entry.Path,$root,[StringComparison]::OrdinalIgnoreCase)) { continue }
        $parent = [IO.Path]::GetDirectoryName($entry.Path)
        if (-not $index.ContainsKey($parent) -or $index[$parent].Kind -cne 'Directory') {
            throw 'Formal save snapshot parent is missing'
        }
    }
    return ,$index
}

# Audit only. A failed isolation check must preserve evidence, never overwrite,
# recreate or move files in the user's formal save directory.
function Get-ProbeSaveAudit {
    param([string]$Directory, [object[]]$Before, [string[]]$ExcludeRelative = @(),
        [string]$ExcludedReason = 'unity-analytics-non-save')
    $issues = [Collections.Generic.List[string]]::new()
    $changed = [Collections.Generic.List[string]]::new()
    $missing = [Collections.Generic.List[string]]::new()
    $added = [Collections.Generic.List[string]]::new()
    $metadataChanged = [Collections.Generic.List[string]]::new()
    $formalChanged = [Collections.Generic.List[string]]::new()
    $formalMissing = [Collections.Generic.List[string]]::new()
    $formalAdded = [Collections.Generic.List[string]]::new()
    $formalMetadataChanged = [Collections.Generic.List[string]]::new()
    $excludedChanged = [Collections.Generic.List[string]]::new()
    $excludedMissing = [Collections.Generic.List[string]]::new()
    $excludedAdded = [Collections.Generic.List[string]]::new()
    $excludedMetadataChanged = [Collections.Generic.List[string]]::new()
    $metadataDetails = [Collections.Generic.List[object]]::new()
    $entries = @()
    $files = @()
    $errorText = ''
    $failureStage = ''
    $stage = 'validate-baseline'
    $excludedPaths = @($ExcludeRelative | ForEach-Object { ConvertTo-ProbeExclusionText $_ } |
        Where-Object { $_ } | Sort-Object -Unique)
    try {
        $expected = ConvertTo-ProbeSaveSnapshotIndex -Entries $Before -Directory $Directory
        $stage = 'capture-current'
        $entries = @(Get-ProbeSaveSnapshot -Directory $Directory)
        $stage = 'validate-current'
        $actual = ConvertTo-ProbeSaveSnapshotIndex -Entries $entries -Directory $Directory
        $stage = 'compare'
        $files = @($entries | Where-Object { $_.Kind -ceq 'File' })
        foreach ($entry in $entries) {
            if (-not $expected.ContainsKey($entry.Path)) { $added.Add($entry.Path) }
            else {
                $previous = $expected[$entry.Path]
                if ($entry.Kind -cne $previous.Kind -or $entry.Hash -cne $previous.Hash -or
                    $entry.Length -ne $previous.Length) { $changed.Add($entry.Path) }
                if ($entry.Path -cne $previous.Path -or $entry.Attributes -ne $previous.Attributes -or
                    $entry.CreationTimeUtcTicks -ne $previous.CreationTimeUtcTicks -or
                    $entry.LastWriteTimeUtcTicks -ne $previous.LastWriteTimeUtcTicks) {
                    $metadataChanged.Add($entry.Path)
                }
            }
        }
        foreach ($entry in $Before) {
            if (-not $actual.ContainsKey($entry.Path)) { $missing.Add($entry.Path) }
        }
        # Raw diffs remain in the receipt as evidence; only non-excluded diffs may fail the audit.
        foreach ($path in $changed) {
            if (Test-ProbeExcludedPath -Path $path -Root $Directory -ExcludeRelative $excludedPaths) { $excludedChanged.Add($path) }
            else { $formalChanged.Add($path) }
        }
        foreach ($path in $missing) {
            if (Test-ProbeExcludedPath -Path $path -Root $Directory -ExcludeRelative $excludedPaths) { $excludedMissing.Add($path) }
            else { $formalMissing.Add($path) }
        }
        foreach ($path in $added) {
            if (Test-ProbeExcludedPath -Path $path -Root $Directory -ExcludeRelative $excludedPaths) { $excludedAdded.Add($path) }
            else { $formalAdded.Add($path) }
        }
        foreach ($path in $metadataChanged) {
            if (Test-ProbeExcludedPath -Path $path -Root $Directory -ExcludeRelative $excludedPaths) { $excludedMetadataChanged.Add($path) }
            else { $formalMetadataChanged.Add($path) }
        }
        foreach ($path in $metadataChanged) {
            if (-not $expected.ContainsKey($path) -or -not $actual.ContainsKey($path)) { continue }
            $beforeEntry = $expected[$path]
            $afterEntry = $actual[$path]
            $metadataDetails.Add([pscustomobject]@{
                path=$path
                beforeHash=$beforeEntry.Hash; afterHash=$afterEntry.Hash
                beforeLength=$beforeEntry.Length; afterLength=$afterEntry.Length
                beforeCreationTimeUtcTicks=$beforeEntry.CreationTimeUtcTicks
                afterCreationTimeUtcTicks=$afterEntry.CreationTimeUtcTicks
                beforeLastWriteTimeUtcTicks=$beforeEntry.LastWriteTimeUtcTicks
                afterLastWriteTimeUtcTicks=$afterEntry.LastWriteTimeUtcTicks
            })
        }
        if ($formalChanged.Count) { $issues.Add('FORMAL_SAVE_CHANGED') }
        if ($formalMissing.Count) { $issues.Add('FORMAL_SAVE_MISSING') }
        if ($formalAdded.Count) { $issues.Add('SAVE_FILE_SET_CHANGED') }
        if ($formalMetadataChanged.Count) { $issues.Add('FORMAL_SAVE_METADATA_CHANGED') }
    } catch {
        $issues.Add('FORMAL_SAVE_AUDIT_FAILED')
        $errorText = $_.Exception.Message
        $failureStage = $stage
    }
    $formalDiffCount = $formalChanged.Count + $formalMissing.Count + $formalAdded.Count + $formalMetadataChanged.Count
    # True means a non-excluded formal-save diff exists; excluded* never participates.
    $formalSaveChanged = ($formalDiffCount -ne 0)
    return [pscustomobject]@{ snapshotVersion=2; failures=@($issues); files=$files; entries=$entries; changed=@($changed);
        missing=@($missing); added=@($added); metadataChanged=@($metadataChanged);
        formalChanged=@($formalChanged); formalMissing=@($formalMissing); formalAdded=@($formalAdded);
        formalMetadataChanged=@($formalMetadataChanged);
        excludedPaths=@($excludedPaths); excludedReason=$ExcludedReason;
        excludedChanged=@($excludedChanged); excludedMissing=@($excludedMissing);
        excludedAdded=@($excludedAdded); excludedMetadataChanged=@($excludedMetadataChanged);
        formalSaveChanged=$formalSaveChanged;
        formalSaveConclusion=$(if ($formalSaveChanged) { 'FORMAL_SAVE_CHANGED' } else { 'FORMAL_SAVE_UNCHANGED' });
        metadataDetails=@($metadataDetails);
        error=$errorText; failureStage=$failureStage; readOnly=$true
        scope='Default-stream SHA256, length, creation/write timestamps, attributes and directory topology; not write-history, ACL, alternate-stream, registry or OS isolation proof.' }
}

function Test-ProbeOwnedProcessIdentity {
    param([int]$ProcessId, [datetime]$StartedAt, [string]$Executable,
        [int]$CurrentProcessId, [datetime]$CurrentStartedAt, [string]$CurrentExecutable)
    return $ProcessId -gt 0 -and $CurrentProcessId -eq $ProcessId -and
        $StartedAt -ne [datetime]::MinValue -and
        $CurrentStartedAt.ToUniversalTime() -eq $StartedAt.ToUniversalTime() -and
        -not [string]::IsNullOrWhiteSpace($Executable) -and
        -not [string]::IsNullOrWhiteSpace($CurrentExecutable) -and
        [string]::Equals($Executable, $CurrentExecutable, [StringComparison]::OrdinalIgnoreCase)
}

function Stop-ProbeOwnedProcess {
    param([object]$Process, [datetime]$StartedAt, [string]$Executable,
        [ValidateRange(1,30000)][int]$WaitMilliseconds = 5000)
    $current = $null
    try {
        $Process.Refresh()
        # PowerShell may surface a failed property getter as $null rather than
        # a catchable exception. Never coerce an unknown/string exit state.
        $processExitState = $Process.HasExited
        if ($processExitState -isnot [bool]) { return 'PROCESS_EXIT_STATE_UNVERIFIED' }
        if ($processExitState) { return '' }
        $current = Get-Process -Id $Process.Id -ErrorAction SilentlyContinue
        if ($null -eq $current) { return 'PROCESS_OWNERSHIP_UNVERIFIED' }
        # Keep the handle bound to this process while checking identity and killing;
        # a later reuse of the PID must not change which process is addressed.
        $heldHandle = $current.Handle
        if ($heldHandle -isnot [intptr] -or $heldHandle -eq [intptr]::Zero) { return 'PROCESS_OWNERSHIP_UNVERIFIED' }
        $currentExitState = $current.HasExited
        if ($currentExitState -isnot [bool]) { return 'PROCESS_EXIT_STATE_UNVERIFIED' }
        if ($currentExitState) { return '' }
        if (-not (Test-ProbeOwnedProcessIdentity -ProcessId $Process.Id -StartedAt $StartedAt -Executable $Executable `
            -CurrentProcessId $current.Id -CurrentStartedAt $current.StartTime -CurrentExecutable $current.Path)) {
            return 'PROCESS_OWNERSHIP_CHANGED'
        }
        $current.Kill()
        if (-not $current.WaitForExit($WaitMilliseconds)) { return 'OWNED_EXIT_FAILED' }
        return ''
    } catch { return 'PROCESS_CLEANUP_FAILED' }
    finally { if ($null -ne $current) { $current.Dispose() } }
}

# StartedAt deliberately remains object until inside the protected body: a
# missing creation time must not throw during parameter binding and skip audits.
function Complete-ProbeOwnedProcess {
    param([object]$Process, [object]$StartedAt, [string]$Executable,
        [string]$Kind, [int]$GraceWaitMilliseconds = 0, [int]$WaitMilliseconds = 5000)
    $issues = [Collections.Generic.List[string]]::new()
    $disposed = $false
    if ($null -eq $Process) { return [pscustomobject]@{ failures=@(); disposed=$false } }
    try {
        $identityKnown = $StartedAt -is [datetime] -and $StartedAt -ne [datetime]::MinValue -and
            -not [string]::IsNullOrWhiteSpace($Executable)
        if (-not $identityKnown) { $issues.Add($Kind + '_PROCESS_OWNERSHIP_UNVERIFIED') }
        if ($GraceWaitMilliseconds -gt 0) {
            try { $null = $Process.WaitForExit($GraceWaitMilliseconds) }
            catch { $issues.Add($Kind + '_GRACE_WAIT_FAILED') }
        }
        # A failed grace wait does not suppress the independent, freshly
        # verified stop attempt. Unknown identity never gets that attempt.
        if ($identityKnown) {
            $cleanup = Stop-ProbeOwnedProcess -Process $Process -StartedAt $StartedAt -Executable $Executable -WaitMilliseconds $WaitMilliseconds
            if ($cleanup) { $issues.Add($Kind + '_' + $cleanup) }
        }
    } catch { $issues.Add($Kind + '_FINALIZATION_FAILED') }
    finally {
        try { $Process.Dispose(); $disposed = $true }
        catch { $issues.Add($Kind + '_DISPOSE_FAILED') }
    }
    return [pscustomobject]@{ failures=@($issues); disposed=$disposed }
}

# This is the runner's actual finally orchestration, also exercised with fake
# processes and throwing audit callbacks. No step may suppress a later owner,
# the read-only save/file audit, or mutex release. Process disposal is not exit.
function Invoke-ProbeRunSafetyFinalization {
    param([object[]]$Owners, [string]$Executable, [object]$Mutex, [bool]$Locked,
        [scriptblock]$FaultAudit, [scriptblock]$SaveAudit, [scriptblock]$FileAudit)
    $issues = [Collections.Generic.List[string]]::new()
    $processes = [Collections.Generic.List[object]]::new()
    try {
        foreach ($owner in $Owners) {
            try {
                if ($null -eq $owner.Process) { throw 'Registered game process is missing' }
                $result = Complete-ProbeOwnedProcess -Process $owner.Process -StartedAt $owner.Start -Executable $Executable -Kind GAME -WaitMilliseconds 10000
                $processes.Add([pscustomobject]@{ role=$owner.Role; kind='GAME'; result=$result })
                foreach ($issue in $result.failures) { $issues.Add($issue + ' ' + $owner.Role) }
            } catch { $issues.Add('GAME_FINALIZATION_FAILED ' + $owner.Role) }
        }
        foreach ($owner in $Owners) {
            try {
                if ($null -eq $owner.Capture) { continue }
                $result = Complete-ProbeOwnedProcess -Process $owner.Capture -StartedAt $owner.CaptureStart -Executable $owner.CapturePath -Kind CAPTURE -GraceWaitMilliseconds 2000
                $processes.Add([pscustomobject]@{ role=$owner.Role; kind='CAPTURE'; result=$result })
                foreach ($issue in $result.failures) { $issues.Add($issue + ' ' + $owner.Role) }
            } catch { $issues.Add('CAPTURE_FINALIZATION_FAILED ' + $owner.Role) }
        }
        foreach ($step in @(@{ Name='FAULT'; Action=$FaultAudit }, @{ Name='SAVE'; Action=$SaveAudit }, @{ Name='FORMAL_FILE'; Action=$FileAudit })) {
            try {
                if ($null -eq $step.Action) { throw 'Required finalization audit is missing' }
                foreach ($issue in @(& $step.Action)) { if ($issue) { $issues.Add([string]$issue) } }
            } catch { $issues.Add($step.Name + '_AUDIT_FAILED: ' + $_.Exception.Message) }
        }
    } finally {
        if ($Locked) {
            try { $Mutex.ReleaseMutex() }
            catch { $issues.Add('MUTEX_RELEASE_FAILED') }
        }
        try { $Mutex.Dispose() }
        catch { $issues.Add('MUTEX_DISPOSE_FAILED') }
    }
    return [pscustomobject]@{ failures=@($issues); processes=@($processes); auditsReadOnly=$true }
}
