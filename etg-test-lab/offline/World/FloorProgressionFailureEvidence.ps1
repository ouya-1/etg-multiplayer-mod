#requires -Version 7.0
# #245 lane-245-a1: failure-evidence aggregation for the five-floor progression fixture.
# Dot-sourced by etg-test-lab/offline/World/test_floor_progression_native.ps1 and by the offline harness
# (etg-test-lab/offline/World/test_floor_progression_failure_evidence.ps1). Every function is read-only and returns a
# value instead of throwing: a wrapper must never lose its original throw text because this helper
# failed. Sources are read in this order (plan bdd4daf0 §3.2):
#   fresh A/B floor-progression.json (after arm only) -> native/floor-progression-failure.json ->
#   A/B realplay.log COMBAT/PROGRESSION lines -> runner.log tail -> A/B done.txt -> wrapper text.
# The freshness rule (plan R2) keeps a stale receipt (status not FAIL / failedFloor<=0 / missing the
# new failure* fields) out of the phase/floor answer; it is still listed as a missing source.

function Get-WalkFailureClass {
    [CmdletBinding()]
    param([string]$Text)
    $result = [ordered]@{ class = 'UNKNOWN'; kind = ''; classDetail = '' }
    if ([string]::IsNullOrWhiteSpace($Text)) { $result.classDetail = 'empty-text'; return $result }
    # Only the three walk prefixes are walk verdicts; a barrier/runner timeout must never be
    # relabelled as one (plan §3.2, momus constraint 4).
    if ($Text.Contains('Combat native room walk ')) {
        $result.class = 'WALK_TIMEOUT'; $result.kind = 'walk-room-deadline'; return $result
    }
    if ($Text.Contains('Combat walk fallback exhausted ')) {
        $result.class = 'WALK_TIMEOUT'; $result.kind = 'walk-fallback-exhausted'; return $result
    }
    if ($Text.Contains('Combat room did not clear ')) {
        $result.class = 'ROOM_CLEAR_TIMEOUT'; $result.kind = 'room-clear-timeout'; return $result
    }
    # The probe's own realplay lines do not repeat the exception prefix (the prefix only exists in
    # runner.log/done.txt); the marker plus its reason token is the native-side classification.
    if ($Text.Contains('COMBAT-WALK-FAILED')) {
        $result.class = 'WALK_TIMEOUT'
        if ($Text.Contains('reason=room-deadline')) { $result.kind = 'walk-room-deadline' }
        return $result
    }
    if ($Text.Contains('COMBAT-WALK-FALLBACK level=3')) {
        $result.class = 'WALK_TIMEOUT'; $result.kind = 'walk-fallback-exhausted'; return $result
    }
    if ($Text -match 'TIMEDOUT|UNRESPONSIVE|EARLY_EXIT_OR_INCOMPLETE|STARTUP_NO_FRAME_HEARTBEAT|FRAME_HEARTBEAT_STALLED|child killed') {
        $result.class = 'RUNNER_TIMEOUT'; $result.classDetail = 'runner-keyword'; return $result
    }
    $result.classDetail = 'no-known-prefix'
    return $result
}

# Splits one diagnostic line into key/value pairs. Values may contain spaces inside parentheses
# (goal=(84.5, 174.5), door=Name(Clone)@(62.0, 185.0, 185.0)), so the line is split on the next
# " key=" token instead of on every space.
function ConvertFrom-FloorProgressionLine {
    [CmdletBinding()]
    param([string]$Line)
    $pairs = [ordered]@{}
    if ([string]::IsNullOrWhiteSpace($Line)) { return $pairs }
    foreach ($token in ($Line -split ' (?=[A-Za-z_][A-Za-z0-9_]*=)')) {
        $eq = $token.IndexOf('=')
        if ($eq -le 0) { continue }
        $key = $token.Substring(0, $eq).Trim()
        $value = $token.Substring($eq + 1).Trim()
        if ($key -match '^[A-Za-z_][A-Za-z0-9_]*$' -and -not $pairs.Contains($key)) { $pairs[$key] = $value }
    }
    return $pairs
}

function Get-RoleLogEvidence {
    [CmdletBinding()]
    param([string]$Path)
    $info = [ordered]@{
        present = $false; walkLine = ''; fallbackLine = ''; rejectionLine = ''
        enterFloor = 0; failFloor = 0; rooms = @(); positionLine = ''
    }
    if ([string]::IsNullOrWhiteSpace($Path) -or -not (Test-Path -LiteralPath $Path)) { return $info }
    $info.present = $true
    $tail = @(Get-Content -LiteralPath $Path -Tail 1200 -ErrorAction SilentlyContinue)
    $rooms = New-Object System.Collections.Generic.List[string]
    foreach ($line in $tail) {
        if ($line -match ' COMBAT-WALK-FAILED ') { $info.walkLine = $line }
        if ($line -match ' COMBAT-WALK-FALLBACK level=3 ') { $info.fallbackLine = $line }
        if ($line -match 'PROGRESSION-FAIL ') { $info.rejectionLine = $line }
        if ($line -match 'PROGRESSION-ENTER floor=(?<floor>\d+)') { $info.enterFloor = [int]$Matches['floor'] }
        if ($line -match 'PROGRESSION-FAIL floor=(?<floor>\d+)') { $info.failFloor = [int]$Matches['floor'] }
        if ($line -match 'COMBAT-ROOM floor=\d+ step=\d+ name=(?<room>\S+)') { $rooms.Add($Matches['room']) }
        if ($line -match ' COMBAT-WALK-STALL') { $info.positionLine = $line }
        if ($line -match ' COMBAT-WALK-WARP ') { $info.positionLine = $line }
    }
    $info.rooms = @($rooms)
    return $info
}

function Get-FloorProgressionFailureEvidence {
    [CmdletBinding()]
    param(
        [string]$NativeRun,
        [string]$Out,
        [int]$ChildExit,
        [string]$RunnerLogPath,
        [string]$ErrorText = ''
    )
    $evidence = [ordered]@{
        schema = 1
        generatedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
        source = 'native-logs'
        childExit = $ChildExit
        class = 'UNKNOWN'
        kind = ''
        classDetail = ''
        failedFloor = 0
        phase = ''
        role = ''
        room = ''
        target = ''
        goal = ''
        nearest = ''
        next = ''
        door = ''
        sealed = $false
        elapsedMs = 0
        deadlineSeconds = 0
        lastPosition = ''
        walkLine = ''
        route = @()
        peerStatus = [ordered]@{}
        runnerLogTail = @()
        lastWalkFailureLine = ''
        exceptionText = ''
        missingSources = @()
    }
    try {
        $native = ''
        if (-not [string]::IsNullOrWhiteSpace($NativeRun)) { $native = [IO.Path]::GetFullPath($NativeRun) }
        $outDir = ''
        if (-not [string]::IsNullOrWhiteSpace($Out)) { $outDir = [IO.Path]::GetFullPath($Out) }
        $runnerLog = $RunnerLogPath
        if ([string]::IsNullOrWhiteSpace($runnerLog) -and $outDir.Length -gt 0) {
            $runnerLog = Join-Path $outDir 'runner.log'
        }

        # ---- shared failure marker (native/floor-progression-failure.json, root = -etgm-real-root) ----
        $marker = $null
        $markerDetail = ''
        $markerPath = ''
        if ($native.Length -gt 0) { $markerPath = Join-Path $native 'floor-progression-failure.json' }
        if ($markerPath.Length -gt 0 -and (Test-Path -LiteralPath $markerPath)) {
            try { $marker = Get-Content -LiteralPath $markerPath -Raw | ConvertFrom-Json }
            catch { $evidence.missingSources += 'failure-marker:bad-json'; $marker = $null }
            if ($null -ne $marker -and $null -ne $marker.detail) { $markerDetail = [string]$marker.detail }
        } else {
            $evidence.missingSources += 'failure-marker:missing'
        }

        # ---- A/B receipts with the R2 freshness rule ----
        $peer = [ordered]@{}
        foreach ($role in @('A', 'B')) {
            $entry = [ordered]@{ role = $role; present = $false; stale = $true; receipt = $null }
            $receiptPath = ''
            if ($native.Length -gt 0) { $receiptPath = Join-Path (Join-Path $native $role) 'floor-progression.json' }
            if ($receiptPath.Length -gt 0 -and (Test-Path -LiteralPath $receiptPath)) {
                $entry.present = $true
                try {
                    $receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
                    $entry.receipt = $receipt
                    $hasFields = $null -ne $receipt.PSObject.Properties['failureKind']
                    $fresh = ([string]$receipt.status -eq 'FAIL') -and ([int]$receipt.failedFloor -gt 0) -and $hasFields -and (-not [string]::IsNullOrEmpty([string]$receipt.failureKind))
                    $entry.stale = -not $fresh
                    if (-not $fresh) { $evidence.missingSources += "receipt-${role}:stale" }
                } catch {
                    $evidence.missingSources += "receipt-${role}:bad-json"
                    $entry.receipt = $null
                }
            } else {
                $evidence.missingSources += "receipt-${role}:missing"
            }
            $peer[$role] = $entry
            $status = [ordered]@{ status = 'missing'; failedFloor = 0; failure = ''; stage = ''; failureKind = ''; failureRoom = ''; stale = $true }
            if ($null -ne $entry.receipt) {
                $r = $entry.receipt
                $status.status = [string]$r.status
                $status.failedFloor = [int]$r.failedFloor
                $status.failure = [string]$r.failure
                $status.stage = [string]$r.stage
                if ($null -ne $r.PSObject.Properties['failureKind']) { $status.failureKind = [string]$r.failureKind }
                if ($null -ne $r.PSObject.Properties['failureRoom']) { $status.failureRoom = [string]$r.failureRoom }
                $status.stale = [bool]$entry.stale
            }
            $evidence.peerStatus[$role] = $status
        }

        # ---- A/B realplay.log evidence ----
        $logs = [ordered]@{}
        foreach ($role in @('A', 'B')) {
            $path = ''
            if ($native.Length -gt 0) { $path = Join-Path (Join-Path $native $role) 'realplay.log' }
            $info = Get-RoleLogEvidence -Path $path
            if (-not $info.present) { $evidence.missingSources += "realplay-${role}:missing" }
            $logs[$role] = $info
        }

        # ---- runner.log tail + PROBE_FAILED / done.txt ----
        $runnerTail = @()
        $probeFailed = ''
        if ($runnerLog.Length -gt 0 -and (Test-Path -LiteralPath $runnerLog)) {
            $runnerTail = @(Get-Content -LiteralPath $runnerLog -Tail 60 -ErrorAction SilentlyContinue)
            foreach ($line in $runnerTail) {
                if ($line -match 'PROBE_FAILED ') { $probeFailed = $line }
            }
        }
        if ($runnerTail.Count -eq 0) { $evidence.missingSources += 'runner-log:missing' }
        $evidence.runnerLogTail = @($runnerTail)
        $doneText = ''
        foreach ($role in @('A', 'B')) {
            $done = ''
            if ($native.Length -gt 0) { $done = Join-Path (Join-Path $native $role) 'done.txt' }
            if ($done.Length -gt 0 -and (Test-Path -LiteralPath $done)) {
                try { $text = [IO.File]::ReadAllText($done) } catch { $text = '' }
                if ($text.StartsWith('FAIL')) { $doneText = $text; break }
            }
        }

        # ---- pick the failing role ----
        $failRole = ''
        foreach ($role in @('A', 'B')) {
            if ($logs[$role].walkLine.Length -gt 0) { $failRole = $role; break }
        }
        if ($failRole.Length -eq 0) {
            foreach ($role in @('A', 'B')) {
                if ($logs[$role].rejectionLine.Length -gt 0) { $failRole = $role; break }
            }
        }
        if ($failRole.Length -eq 0 -and $null -ne $marker -and -not [string]::IsNullOrEmpty([string]$marker.role)) {
            $candidate = ([string]$marker.role).Trim().ToUpperInvariant()
            if ($candidate -eq 'A' -or $candidate -eq 'B') { $failRole = $candidate }
        }
        if ($failRole.Length -eq 0 -and $probeFailed -match 'PROBE_FAILED (?<role>[AB]):') { $failRole = $Matches['role'] }
        if ($failRole.Length -eq 0) { $failRole = 'A' }
        $evidence.role = $failRole
        $roleLog = $logs[$failRole]
        $evidence.walkLine = [string]$roleLog.walkLine
        $evidence.lastWalkFailureLine = [string]$roleLog.walkLine
        if ($evidence.lastWalkFailureLine.Length -eq 0) { $evidence.lastWalkFailureLine = [string]$roleLog.fallbackLine }
        if ($evidence.lastWalkFailureLine.Length -eq 0) { $evidence.lastWalkFailureLine = $probeFailed }

        # ---- class/kind: fresh receipt -> walk lines -> marker -> runner text -> wrapper text ----
        $freshReceipt = $null
        if (-not $peer[$failRole].stale) { $freshReceipt = $peer[$failRole].receipt }
        $kind = ''
        $class = 'UNKNOWN'
        $classDetail = ''
        if ($null -ne $freshReceipt -and -not [string]::IsNullOrEmpty([string]$freshReceipt.failureKind)) {
            $kind = [string]$freshReceipt.failureKind
            $class = if ($kind -eq 'room-clear-timeout') { 'ROOM_CLEAR_TIMEOUT' } else { 'WALK_TIMEOUT' }
            $evidence.source = 'receipt'
        }
        if ($kind.Length -eq 0) {
            $candidates = @(
                [string]$roleLog.walkLine,
                [string]$roleLog.fallbackLine,
                [string]$roleLog.rejectionLine,
                $probeFailed,
                $doneText,
                $markerDetail,
                $ErrorText
            )
            foreach ($candidate in $candidates) {
                if ([string]::IsNullOrWhiteSpace($candidate)) { continue }
                $classified = Get-WalkFailureClass -Text $candidate
                if ($classified.class -ne 'UNKNOWN') {
                    $class = $classified.class
                    $kind = $classified.kind
                    $classDetail = $classified.classDetail
                    break
                }
                if ($classDetail.Length -eq 0) { $classDetail = $classified.classDetail }
            }
        }
        # The marker carries the fixture's own reason/kind pair when it is the only source left.
        if ($kind.Length -eq 0 -and $null -ne $marker) {
            $reason = [string]$marker.reason
            if ($reason -eq 'room-clear-timeout') { $class = 'ROOM_CLEAR_TIMEOUT'; $kind = $reason }
            elseif ($reason -eq 'walk-timeout') {
                $class = 'WALK_TIMEOUT'
                if ($markerDetail -match 'kind=(?<kind>[a-z-]+)') { $kind = $Matches['kind'] }
            }
        }
        if ($class -eq 'UNKNOWN' -and $null -ne $marker -and -not [string]::IsNullOrEmpty([string]$marker.reason)) {
            $classDetail = 'marker-reason=' + [string]$marker.reason
        }
        $evidence.class = $class
        $evidence.kind = $kind
        $evidence.classDetail = $classDetail

        # ---- phase ----
        $phase = ''
        if ($null -ne $freshReceipt -and $null -ne $freshReceipt.PSObject.Properties['failurePhase']) {
            $phase = [string]$freshReceipt.failurePhase
        }
        if ($phase.Length -eq 0 -and $markerDetail -match 'phase=(?<phase>[a-z-]+)') { $phase = $Matches['phase'] }
        if ($phase.Length -eq 0 -and $null -ne $freshReceipt -and $null -ne $freshReceipt.PSObject.Properties['stage']) {
            $stage = [string]$freshReceipt.stage
            if ($stage -match 'boss approach') { $phase = 'boss-approach' }
            elseif ($stage -match 'boss room') { $phase = 'boss-room' }
            elseif ($stage -match 'boss egress') { $phase = 'exit-route' }
        }
        $evidence.phase = $phase

        # ---- floor ----
        $failedFloor = 0
        if ($null -ne $freshReceipt) { $failedFloor = [int]$freshReceipt.failedFloor }
        if ($failedFloor -le 0 -and [int]$roleLog.failFloor -gt 0) { $failedFloor = [int]$roleLog.failFloor }
        if ($failedFloor -le 0 -and [int]$roleLog.enterFloor -gt 0) { $failedFloor = [int]$roleLog.enterFloor }
        if ($failedFloor -le 0 -and $null -ne $marker) { $failedFloor = [int]$marker.floor }
        $evidence.failedFloor = $failedFloor

        # ---- detail fields from the walk/stall lines ----
        $detailLine = [string]$roleLog.walkLine
        if ($detailLine.Length -eq 0) { $detailLine = [string]$roleLog.fallbackLine }
        if ($detailLine.Length -eq 0) { $detailLine = $probeFailed }
        if ($detailLine.Length -eq 0) { $detailLine = $markerDetail }
        if ($detailLine.Length -eq 0) { $detailLine = $doneText }
        if ($detailLine.Length -eq 0) { $detailLine = $ErrorText }
        if ($detailLine.Length -gt 0) {
            $pairs = ConvertFrom-FloorProgressionLine -Line $detailLine
            foreach ($key in @('room', 'target', 'goal', 'nearest', 'next', 'door')) {
                if ($pairs.Contains($key)) { $evidence[$key] = [string]$pairs[$key] }
            }
            if ($pairs.Contains('sealed')) { $evidence.sealed = ([string]$pairs['sealed'] -eq 'True') }
        }
        # The wrapper's PROBE_FAILED text names the room after the exception prefix instead of using
        # room= (the probe's own COMBAT-WALK-FAILED line does carry room=). Apply the same fallback
        # the fixture uses so a runner.log-only (before arm) evidence still publishes the room.
        if ($evidence.room.Length -eq 0 -and $detailLine.Length -gt 0) {
            foreach ($prefix in @('Combat native room walk ', 'Combat room did not clear ')) {
                $at = $detailLine.IndexOf($prefix, [StringComparison]::Ordinal)
                if ($at -lt 0) { continue }
                $roomText = $detailLine.Substring($at + $prefix.Length).Trim()
                $spaceAt = $roomText.IndexOf(' ')
                if ($spaceAt -gt 0) { $roomText = $roomText.Substring(0, $spaceAt) }
                $evidence.room = $roomText.Trim()
                break
            }
        }
        $positionText = ''
        if ([string]$roleLog.positionLine -match ' COMBAT-WALK-STALL') {
            $positionPairs = ConvertFrom-FloorProgressionLine -Line ([string]$roleLog.positionLine)
            foreach ($key in @('stop', 'bestAt', 'from', 'to')) {
                if ($positionPairs.Contains($key)) { $positionText = [string]$positionPairs[$key]; break }
            }
        }
        $evidence.lastPosition = $positionText

        # ---- thresholds / elapsed ----
        if ($kind -eq 'walk-room-deadline') { $evidence.deadlineSeconds = 75 }
        if ($null -ne $freshReceipt -and $null -ne $freshReceipt.PSObject.Properties['failureElapsedMs']) {
            $evidence.elapsedMs = [int]$freshReceipt.failureElapsedMs
        } else {
            $evidence.missingSources += 'elapsed-ms:unavailable'
        }

        # ---- route (realplay.log COMBAT-ROOM sequence, best effort) ----
        $rooms = @($roleLog.rooms)
        if ($rooms.Count -gt 0) { $evidence.route = @($rooms) } else { $evidence.missingSources += 'route:missing' }

        # ---- exception text ----
        $exceptionText = ''
        if (-not [string]::IsNullOrWhiteSpace($probeFailed)) { $exceptionText = $probeFailed }
        elseif (-not [string]::IsNullOrWhiteSpace($doneText)) { $exceptionText = $doneText }
        elseif (-not [string]::IsNullOrWhiteSpace($ErrorText)) { $exceptionText = $ErrorText }
        $evidence.exceptionText = $exceptionText
        return $evidence
    }
    catch {
        $evidence.class = 'UNKNOWN'
        $evidence.classDetail = 'helper-exception: ' + $_.Exception.Message
        $evidence.missingSources += 'helper-exception'
        return $evidence
    }
}

function Format-FloorProgressionFailureEvidenceSummary {
    [CmdletBinding()]
    param($Evidence)
    try {
        if ($null -eq $Evidence) { return 'class=UNKNOWN' }
        $class = [string]$Evidence.class
        if ($class.Length -eq 0) { $class = 'UNKNOWN' }
        $kind = [string]$Evidence.kind
        if ($kind.Length -eq 0) { $kind = '-' }
        $phase = [string]$Evidence.phase
        if ($phase.Length -eq 0) { $phase = '-' }
        $room = [string]$Evidence.room
        if ($room.Length -eq 0) { $room = '-' }
        $target = [string]$Evidence.target
        if ($target.Length -eq 0) { $target = '-' }
        return "class=$class kind=$kind floor=$([int]$Evidence.failedFloor) phase=$phase room=$room target=$target"
    } catch {
        return 'class=UNKNOWN'
    }
}
