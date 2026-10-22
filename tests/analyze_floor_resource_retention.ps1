#requires -Version 7.0
# #274 offline analyzer: floor-resource retention evidence for one native floor-progression run.
#
# Input : one native run directory (the -Out of tests/test_floor_progression_native.ps1).
# Output: retention-analysis.json + retention-analysis.md under -Out.
#
# Scope (momus B2 / minilead 2026-10-23): the analyzer only emits the observed windows, tables and
# sequences. A1(a)/(c)/(d) and A2 classification are evidence judgements made on this output, not
# hard-coded FAIL rules here. The only verdicts this script owns are data integrity:
#   PASS(有限)        every required artifact parsed and every floor window table was produced
#   FAIL_DATA         missing/malformed frame, floor or snapshot data
#   UNCOVERED(U1/U2)  no RESOURCE-SNAPSHOT lines (cache entries/sources unobservable)
#   UNCOVERED(...)    snapshots or windows incomplete
# Known limits carried into every report: U3 resource bytes/reference chains, U4 cleanup instant
# (only approximated by enter(N+1) / World rows), U5 RSS, U6 GC pause duration (gc0/1/2 are one
# Boehm counter; only event counts), U7 three-floor random dungeon, U9 Goop growth needs F1 rows.
[CmdletBinding()]
param(
    [string]$Run,
    [string]$Out,
    [switch]$SelfTest,
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }

$Root = [IO.Path]::GetFullPath($Root)
$invariant = [Globalization.CultureInfo]::InvariantCulture
$frameHeader = "seconds	deltaMs	frame	loading	wallClock	clockText	gc0	gc1	gc2	heapBytes	heapSizeBytes"
$floorHeader = "role	floor	floorCounter	foyer	nativeFloorReady	readyUtc	peerReadyUtc	fingerprint	peerFingerprint	dungeonSha	peerDungeonSha	descriptorToLoadStartMs	startupTimerMs	startupSnapshotWaitMs	startupPrepareMs	hostReadyToClientReadyMs	criteria	passed"
$snapshotTables = [ordered]@{}
foreach ($name in @('pendingProjectiles', 'removedProjectileIds', 'hostProjectileIds',
        'lateCreateProjectileIds', 'lateCreateProjectileOrder', 'remoteProjectiles',
        'remoteProjectileIds', 'hostProjectiles', 'enemyBulletTemplates', 'descriptorCatalog',
        'goopBatch', 'goopJournal', 'goopUnresolvedOpIds', 'goopUnresolvedAsks', 'goopDefinitions',
        'goopReceivedDefinitionKeys', 'goopRegisteredDefinitionKeys', 'goopDefinitionIndex',
        'goopDefinitionByName')) { $snapshotTables[$name] = $null }
$cacheNames = @('enemyTemplateCache', 'GoopDefinitionCache')
$keyTables = @('remoteProjectiles', 'hostProjectiles', 'ownerResourceKeys', 'enemyBulletTemplates', 'descriptorCatalog')
$idTables = @('pendingProjectiles', 'removedProjectileIds', 'hostProjectileIds', 'lateCreateProjectileIds', 'lateCreateProjectileOrder')

function Get-Percentile {
    param([double[]]$Sorted, [double]$Percent)
    if ($null -eq $Sorted -or $Sorted.Count -eq 0) { return $null }
    $index = [math]::Floor((($Percent / 100.0) * ($Sorted.Count - 1)) + 0.5)
    if ($index -lt 0) { $index = 0 }
    if ($index -ge $Sorted.Count) { $index = $Sorted.Count - 1 }
    [math]::Round($Sorted[[int]$index], 3)
}

function Read-FrameTimes {
    param([string]$Path)
    $result = [pscustomobject]@{
        exists = (Test-Path -LiteralPath $Path -PathType Leaf)
        rows = @()
        errors = @()
        headerOk = $false
    }
    if (-not $result.exists) { return $result }
    $lines = [IO.File]::ReadAllLines($Path)
    if ($lines.Count -eq 0) { $result.errors += 'empty-file'; return $result }
    $header = $lines[0].TrimEnd([char]13)
    $result.headerOk = ($header -eq $frameHeader)
    if (-not $result.headerOk) { $result.errors += ('header-mismatch: ' + $header); return $result }
    $rows = [System.Collections.Generic.List[object]]::new()
    for ($lineIndex = 1; $lineIndex -lt $lines.Count; $lineIndex++) {
        $line = $lines[$lineIndex]
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        $cells = $line.Split([char]9)
        if ($cells.Count -ne 11) {
            $result.errors += ("line $($lineIndex + 1): column-count=$($cells.Count)")
            continue
        }
        $seconds = 0.0; $deltaMs = 0.0; $heapBytes = 0L; $heapSizeBytes = 0L
        $frame = 0; $gc0 = 0; $gc1 = 0; $gc2 = 0
        $ok = [double]::TryParse($cells[0], [Globalization.NumberStyles]::Float, $invariant, [ref]$seconds) -and
              [double]::TryParse($cells[1], [Globalization.NumberStyles]::Float, $invariant, [ref]$deltaMs) -and
              [int]::TryParse($cells[2], [ref]$frame) -and
              [int]::TryParse($cells[6], [ref]$gc0) -and
              [int]::TryParse($cells[7], [ref]$gc1) -and
              [int]::TryParse($cells[8], [ref]$gc2) -and
              [long]::TryParse($cells[9], [ref]$heapBytes) -and
              [long]::TryParse($cells[10], [ref]$heapSizeBytes)
        if (-not $ok) { $result.errors += ("line $($lineIndex + 1): numeric-parse"); continue }
        $loading = $false
        if (-not [bool]::TryParse($cells[3], [ref]$loading)) {
            $result.errors += ("line $($lineIndex + 1): loading-parse")
            continue
        }
        $wallClock = [DateTimeOffset]::MinValue
        $wallOk = [DateTimeOffset]::TryParse($cells[4], $invariant, [Globalization.DateTimeStyles]::AssumeUniversal, [ref]$wallClock)
        if (-not $wallOk) { $result.errors += ("line $($lineIndex + 1): wallClock-parse"); continue }
        $rows.Add([pscustomobject]@{
            seconds = $seconds; deltaMs = $deltaMs; frame = $frame; loading = $loading
            wallClock = $wallClock; clockText = $cells[5]
            gc0 = $gc0; gc1 = $gc1; gc2 = $gc2
            heapBytes = $heapBytes; heapSizeBytes = $heapSizeBytes
            deltaGc0 = 0; deltaGc1 = 0; deltaGc2 = 0
        })
    }
    for ($i = 1; $i -lt $rows.Count; $i++) {
        $d0 = $rows[$i].gc0 - $rows[$i - 1].gc0
        $d1 = $rows[$i].gc1 - $rows[$i - 1].gc1
        $d2 = $rows[$i].gc2 - $rows[$i - 1].gc2
        if ($d0 -lt 0 -or $d1 -lt 0 -or $d2 -lt 0) { $result.errors += 'gc-counter-reset'; $d0 = 0; $d1 = 0; $d2 = 0 }
        $rows[$i].deltaGc0 = $d0
        $rows[$i].deltaGc1 = $d1
        $rows[$i].deltaGc2 = $d2
    }
    $result.rows = $rows.ToArray()
    $result
}

function Read-FloorTsv {
    param([string]$Path)
    $result = [pscustomobject]@{ exists = (Test-Path -LiteralPath $Path -PathType Leaf); rows = @(); errors = @() }
    if (-not $result.exists) { return $result }
    $lines = [IO.File]::ReadAllLines($Path)
    if ($lines.Count -eq 0) { $result.errors += 'empty-file'; return $result }
    if ($lines[0].TrimEnd([char]13) -ne $floorHeader) { $result.errors += 'header-mismatch'; return $result }
    $rows = [System.Collections.Generic.List[object]]::new()
    for ($i = 1; $i -lt $lines.Count; $i++) {
        if ([string]::IsNullOrWhiteSpace($lines[$i])) { continue }
        $cells = $lines[$i].Split([char]9)
        if ($cells.Count -ne 18) { $result.errors += ("line $($i + 1): column-count=$($cells.Count)"); continue }
        $floor = 0
        if (-not [int]::TryParse($cells[1], [ref]$floor)) { $result.errors += ("line $($i + 1): floor-parse"); continue }
        $rows.Add([pscustomobject]@{
            role = $cells[0]; floor = $floor; readyUtc = $cells[5]
            passed = $cells[17]
        })
    }
    $result.rows = $rows.ToArray()
    $result
}

function ConvertTo-TokenMap {
    param([string]$Text)
    $map = @{}
    foreach ($token in $Text.Split(' ')) {
        if ([string]::IsNullOrEmpty($token)) { continue }
        $at = $token.IndexOf([char]61)
        if ($at -le 0) { continue }
        $map[$token.Substring(0, $at)] = $token.Substring($at + 1)
    }
    $map
}

function ConvertTo-SnapshotValue {
    param([string]$Token)
    if ($null -eq $Token -or $Token -eq 'missing') { return $null }
    $value = 0
    if ([int]::TryParse($Token, [ref]$value)) { return $value }
    $null
}

function Read-RealplayLog {
    param([string]$Path)
    $result = [pscustomobject]@{
        exists = (Test-Path -LiteralPath $Path -PathType Leaf)
        enter = @{}; depart = @{}; pass = $null; heaps = @(); snapshots = @(); errors = @()
    }
    if (-not $result.exists) { return $result }
    $lineNumber = 0
    foreach ($line in [IO.File]::ReadAllLines($Path)) {
        $lineNumber++
        $match = [regex]::Match($line, '^(\d+(?:\.\d+)?)\s+(.*)$')
        if (-not $match.Success) { continue }
        $seconds = [double]::Parse($match.Groups[1].Value, $invariant)
        $rest = $match.Groups[2].Value
        if ($rest -match '^PROGRESSION-ENTER floor=(\d+) role=([AB])') {
            $result.enter["$($Matches[2])/$($Matches[1])"] = $seconds
            continue
        }
        if ($rest -match '^PROGRESSION-DEPART-BEGIN floor=(\d+) role=([AB])') {
            $result.depart["$($Matches[2])/$($Matches[1])"] = $seconds
            continue
        }
        if ($rest -match '^PROGRESSION PASS floors=(\d+)') { $result.pass = $seconds; continue }
        if ($rest -match '^HEAP-COMPOSITION phase=(\w+) floor=(\d+) role=([AB]) (.*)$') {
            $tokens = ConvertTo-TokenMap $Matches[4]
            $result.heaps += [pscustomobject]@{
                phase = $Matches[1]; floor = [int]$Matches[2]; role = $Matches[3]
                replicaEnemies = ConvertTo-SnapshotValue $tokens['replicaEnemies']
                etgmHelpers = ConvertTo-SnapshotValue $tokens['etgmHelpers']
                replicaProjectiles = ConvertTo-SnapshotValue $tokens['replicaProjectiles']
                heapMB = ConvertTo-SnapshotValue $tokens['heapMB']
            }
            continue
        }
        if ($rest -match '^RESOURCE-SNAPSHOT (.*)$') {
            $tokens = ConvertTo-TokenMap $Matches[1]
            $missing = @()
            foreach ($required in @('phase', 'floor', 'role', 'snapshotMs', 'heapBytes', 'heapSizeBytes', 'gc0')) {
                if (-not $tokens.ContainsKey($required)) { $missing += $required }
            }
            if ($missing.Count -gt 0) {
                $result.errors += ("line $($lineNumber): snapshot-missing-fields=" + ($missing -join ','))
                continue
            }
            $caches = [ordered]@{}
            foreach ($cache in $cacheNames) { $caches[$cache] = ConvertTo-SnapshotValue $tokens[$cache] }
            $tables = [ordered]@{}
            foreach ($table in $snapshotTables.Keys) { $tables[$table] = ConvertTo-SnapshotValue $tokens[$table] }
            $keys = [ordered]@{}
            foreach ($table in $keyTables) {
                $raw = $tokens['keys.' + $table]
                if ($null -eq $raw -or $raw -eq 'keys-unavailable') { $keys[$table] = $null }
                elseif ($raw -eq 'none') { $keys[$table] = @() }
                else { $keys[$table] = @($raw.Split(',')) }
            }
            $sources = [ordered]@{}
            foreach ($cache in $cacheNames) {
                $raw = $tokens['src.' + $cache]
                if ($null -eq $raw -or $raw -eq 'keys-unavailable') { $sources[$cache] = $null }
                elseif ($raw -eq 'none') { $sources[$cache] = @() }
                else { $sources[$cache] = @($raw.Split(',')) }
            }
            $ids = [ordered]@{}
            foreach ($table in $idTables) {
                $raw = $tokens['ids.' + $table]
                if ($null -eq $raw -or $raw -eq 'keys-unavailable') { $ids[$table] = $null }
                elseif ($raw -eq 'none') { $ids[$table] = @() }
                else { $ids[$table] = @($raw.Split(',')) }
            }
            $result.snapshots += [pscustomobject]@{
                phase = $tokens['phase']; floor = [int]$tokens['floor']; role = $tokens['role']
                frame = ConvertTo-SnapshotValue $tokens['frame']
                snapshotMs = [double]::Parse($tokens['snapshotMs'], $invariant)
                heapBytes = [long]::Parse($tokens['heapBytes'], $invariant)
                heapSizeBytes = [long]::Parse($tokens['heapSizeBytes'], $invariant)
                gc0 = ConvertTo-SnapshotValue $tokens['gc0']
                caches = $caches; tables = $tables; keys = $keys; sources = $sources; ids = $ids
            }
            continue
        }
    }
    $result
}

function Read-WorldRows {
    param([string]$RunDir)
    $rows = [System.Collections.Generic.List[object]]::new()
    $logsDir = Join-Path $RunDir 'logs'
    $logFiles = @()
    if (Test-Path -LiteralPath $logsDir) { $logFiles = @(Get-ChildItem -LiteralPath $logsDir -Filter '*.log' -File) }
    foreach ($file in $logFiles) {
        $role = '?'
        if ($file.Name -match '^A[-_.]') { $role = 'A' }
        elseif ($file.Name -match '^B[-_.]') { $role = 'B' }
        foreach ($line in [IO.File]::ReadAllLines($file.FullName)) {
            $m = [regex]::Match($line, '^(\d{2}):(\d{2}):(\d{2})\.(\d{3}).*?\b(World|Accepted world)\s+(\d+)\s+destination=')
            if (-not $m.Success) { continue }
            $rows.Add([pscustomobject]@{
                role = $role; kind = $m.Groups[5].Value; floor = [int]$m.Groups[6].Value
                hour = [int]$m.Groups[1].Value; minute = [int]$m.Groups[2].Value
                second = [int]$m.Groups[3].Value; millisecond = [int]$m.Groups[4].Value
            })
        }
    }
    $rows.ToArray()
}

function Convert-WallClockToSeconds {
    param([object]$WorldRow, [object[]]$Frames)
    if ($null -eq $Frames -or $Frames.Count -eq 0) { return $null }
    $anchor = $Frames[0].wallClock
    $target = [DateTimeOffset]::new($anchor.Year, $anchor.Month, $anchor.Day,
        $WorldRow.hour, $WorldRow.minute, $WorldRow.second, $WorldRow.millisecond, $anchor.Offset)
    $best = $null
    foreach ($frame in $Frames) {
        $diff = [math]::Abs(($frame.wallClock - $target).TotalMilliseconds)
        if ($null -eq $best -or $diff -lt $best.joinErrorMs) {
            $best = [pscustomobject]@{ seconds = $frame.seconds; joinErrorMs = [math]::Round($diff, 1) }
        }
    }
    $best
}

function Measure-Window {
    param([object[]]$Frames, [double]$From, [double]$To, [string]$Name)
    $windows = [ordered]@{ name = $Name; from = [math]::Round($From, 3); to = [math]::Round($To, 3); status = 'OK' }
    if ($To -le $From) { $windows.status = 'WINDOW_SHORT'; return [pscustomobject]$windows }
    $selected = @($Frames | Where-Object { $_.seconds -ge $From -and $_.seconds -le $To })
    if ($selected.Count -eq 0) { $windows.status = 'EMPTY'; return [pscustomobject]$windows }
    $deltas = [double[]]@($selected | ForEach-Object { $_.deltaMs } | Sort-Object)
    $windows.n = $selected.Count
    $windows.p50 = Get-Percentile $deltas 50
    $windows.p95 = Get-Percentile $deltas 95
    $windows.p99 = Get-Percentile $deltas 99
    $windows.max = [math]::Round($deltas[$deltas.Count - 1], 3)
    $windows.over50 = @($selected | Where-Object { $_.deltaMs -gt 50 }).Count
    $windows.over100 = @($selected | Where-Object { $_.deltaMs -gt 100 }).Count
    $nonPositive = @($selected | Where-Object { $_.deltaMs -le 0 }).Count
    $gap = 0
    for ($i = 1; $i -lt $selected.Count; $i++) {
        $missing = $selected[$i].frame - $selected[$i - 1].frame - 1
        if ($missing -gt 0) { $gap += $missing }
    }
    $windows.dropped = $gap + $nonPositive
    $windows.loadingShare = [math]::Round((@($selected | Where-Object { $_.loading }).Count / [double]$selected.Count), 3)
    $heap = @($selected | ForEach-Object { $_.heapBytes })
    $windows.heapStart = $heap[0]
    $windows.heapEnd = $heap[$heap.Count - 1]
    $windows.heapPeak = ($heap | Measure-Object -Maximum).Maximum
    $windows.heapDelta = $windows.heapEnd - $windows.heapStart
    $windows.capacityStart = $selected[0].heapSizeBytes
    $windows.capacityEnd = $selected[$selected.Count - 1].heapSizeBytes
    $windows.gcEvents = @($selected | Where-Object { $_.deltaGc0 -gt 0 }).Count
    $windows.gcSameFrame = @($selected | Where-Object { $_.deltaGc0 -gt 0 -and $_.deltaGc1 -gt 0 -and $_.deltaGc2 -gt 0 }).Count
    $windows.gcMismatch = @($selected | Where-Object { $_.deltaGc0 -eq 0 -and ($_.deltaGc1 -gt 0 -or $_.deltaGc2 -gt 0) }).Count
    $gcFrames = @($selected | Where-Object { $_.deltaGc0 -gt 0 } | ForEach-Object { $_.deltaMs } | Sort-Object)
    $nonGcFrames = @($selected | Where-Object { $_.deltaGc0 -le 0 } | ForEach-Object { $_.deltaMs } | Sort-Object)
    $windows.gcP95 = if ($gcFrames.Count -gt 0) { Get-Percentile ([double[]]$gcFrames) 95 } else { $null }
    $windows.nonGcP95 = if ($nonGcFrames.Count -gt 0) { Get-Percentile ([double[]]$nonGcFrames) 95 } else { $null }
    [pscustomobject]$windows
}

function Invoke-RetentionAnalysis {
    param([string]$RunDir, [string]$OutDir)
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    $result = [ordered]@{
        schema = 1; ticket = 274; lane = '274-a1'; mode = 'floor-resource-retention-analysis'
        generatedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
        run = $RunDir
        verdict = 'UNKNOWN'; reasonCodes = @(); notes = @()
        dataErrors = @(); uncovered = @()
        inputs = [ordered]@{}; identity = [ordered]@{ status = 'absent' }
        a1 = [ordered]@{}; a2 = [ordered]@{}; a3 = [ordered]@{}
    }
    $result.uncovered = @('U3 resource bytes/reference chains', 'U5 process RSS/native resources',
        'U6 GC pause duration (gc0/1/2 are one Boehm counter)', 'U7 three-floor random dungeon limits comparability')
    if (-not (Test-Path -LiteralPath $RunDir -PathType Container)) {
        $result.verdict = 'FAIL_DATA'; $result.dataErrors += 'run-directory-missing'
        return $result
    }

    $identityPath = Join-Path $RunDir 'case-result.json'
    $nativeResultPath = Join-Path $RunDir 'native/result.json'
    if (Test-Path -LiteralPath $identityPath) {
        try {
            $case = Get-Content -LiteralPath $identityPath -Raw | ConvertFrom-Json
            $result.identity = [ordered]@{
                status = 'case-result'; productSha256 = $case.productSha256
                head = $case.head; mode = $case.mode; floors = $case.floors; seconds = $case.seconds
            }
        } catch { $result.dataErrors += 'case-result-parse' }
    }
    if (Test-Path -LiteralPath $nativeResultPath) {
        try {
            $native = Get-Content -LiteralPath $nativeResultPath -Raw | ConvertFrom-Json
            $result.identity.native = [ordered]@{ status = $native.status; productHash = $native.productHash; launched = $native.launched }
        } catch { $result.dataErrors += 'native-result-parse' }
    }

    $peers = [ordered]@{}
    $framesByPeer = [ordered]@{}
    $floorByPeer = [ordered]@{}
    $markersByPeer = [ordered]@{}
    $frameErrors = 0
    $missingArtifacts = @()
    foreach ($role in @('A', 'B')) {
        $peerDir = Join-Path $RunDir ("native/" + $role)
        $frames = Read-FrameTimes -Path (Join-Path $peerDir 'frame-times.tsv')
        $floorRows = Read-FloorTsv -Path (Join-Path $peerDir 'floor-progression.tsv')
        $markers = Read-RealplayLog -Path (Join-Path $peerDir 'realplay.log')
        $framesByPeer[$role] = $frames
        $floorByPeer[$role] = $floorRows
        $markersByPeer[$role] = $markers
        $frameErrors += $frames.errors.Count
        if (-not $frames.exists) { $missingArtifacts += "native/$role/frame-times.tsv" }
        if (-not $floorRows.exists) { $missingArtifacts += "native/$role/floor-progression.tsv" }
        if (-not $markers.exists) { $missingArtifacts += "native/$role/realplay.log" }
        if ($markers.errors.Count -gt 0) { $frameErrors += $markers.errors.Count }
    }
    $result.inputs = [ordered]@{
        missing = $missingArtifacts
        peers = [ordered]@{
            A = [ordered]@{ frames = $framesByPeer['A'].rows.Count; floors = $floorByPeer['A'].rows.Count; snapshots = $markersByPeer['A'].snapshots.Count; markerErrors = $markersByPeer['A'].errors.Count }
            B = [ordered]@{ frames = $framesByPeer['B'].rows.Count; floors = $floorByPeer['B'].rows.Count; snapshots = $markersByPeer['B'].snapshots.Count; markerErrors = $markersByPeer['B'].errors.Count }
        }
    }
    if ($missingArtifacts.Count -gt 0) { $result.dataErrors += ('missing-artifacts: ' + ($missingArtifacts -join ',')) }
    if ($frameErrors -gt 0) { $result.dataErrors += "frame-or-marker-errors=$frameErrors" }
    if ($framesByPeer['A'].errors.Count -gt 0) { $result.dataErrors += ('A frame errors: ' + ($framesByPeer['A'].errors -join '; ')) }
    if ($framesByPeer['B'].errors.Count -gt 0) { $result.dataErrors += ('B frame errors: ' + ($framesByPeer['B'].errors -join '; ')) }
    if ($markersByPeer['A'].errors.Count -gt 0) { $result.dataErrors += ('A marker errors: ' + ($markersByPeer['A'].errors -join '; ')) }
    if ($markersByPeer['B'].errors.Count -gt 0) { $result.dataErrors += ('B marker errors: ' + ($markersByPeer['B'].errors -join '; ')) }

    # A1: observed snapshot tables (counts + <=8 key samples + sources). No pass/fail rules here.
    $snapshotTotal = 0
    $a1Peers = @()
    foreach ($role in @('A', 'B')) {
        $snapshots = @($markersByPeer[$role].snapshots | Sort-Object floor, @{ Expression = { if ($_.phase -eq 'enter') { 0 } else { 1 } } })
        $snapshotTotal += $snapshots.Count
        $rows = @()
        foreach ($snapshot in $snapshots) {
            $rows += [ordered]@{
                phase = $snapshot.phase; floor = $snapshot.floor; frame = $snapshot.frame
                snapshotMs = $snapshot.snapshotMs; heapBytes = $snapshot.heapBytes
                heapSizeBytes = $snapshot.heapSizeBytes; gc0 = $snapshot.gc0
                caches = $snapshot.caches; tables = $snapshot.tables
                keys = $snapshot.keys; sources = $snapshot.sources; ids = $snapshot.ids
            }
        }
        $a1Peers += [ordered]@{ role = $role; snapshots = $rows }
    }
    $result.a1 = [ordered]@{
        status = $(if ($snapshotTotal -gt 0) { 'PRESENT' } else { 'UNCOVERED(U1/U2)' })
        tableFields = @($snapshotTables.Keys); keyTables = $keyTables; cacheNames = $cacheNames
        peers = $a1Peers
        note = 'Frozen snapshot lists: ClearProjectileState 10 tables + ClearGoopState 9 tables; key samples are <=8 and may be keys-unavailable. A1(a) cleanup-instant judgement is made on this output (enter(N+1) is a post-cleanup proxy), not by this script.'
    }

    # A2: cache sequences (same output, classified descriptively only).
    $a2Peers = @()
    foreach ($role in @('A', 'B')) {
        $snapshots = @($markersByPeer[$role].snapshots | Sort-Object floor, @{ Expression = { if ($_.phase -eq 'enter') { 0 } else { 1 } } })
        $perCache = [ordered]@{}
        foreach ($cache in $cacheNames) {
            $series = @()
            foreach ($snapshot in $snapshots) {
                $series += [ordered]@{
                    phase = $snapshot.phase; floor = $snapshot.floor
                    count = $snapshot.caches[$cache]; sources = $snapshot.sources[$cache]
                }
            }
            $values = @($series | Where-Object { $null -ne $_.count } | ForEach-Object { $_.count })
            $classification = 'no-snapshots'
            if ($snapshots.Count -gt 0) {
                if ($values.Count -eq 0) { $classification = 'all-missing' }
                elseif (@($values | Where-Object { $_ -gt 0 }).Count -eq 0) { $classification = 'UNCOVERED(cache-never-populated)' }
                else {
                    $nonDecreasing = $true
                    for ($i = 1; $i -lt $values.Count; $i++) { if ($values[$i] -lt $values[$i - 1]) { $nonDecreasing = $false; break } }
                    $wentZero = $false
                    $seenPositive = $false
                    foreach ($value in $values) { if ($value -gt 0) { $seenPositive = $true } elseif ($seenPositive) { $wentZero = $true } }
                    if ($nonDecreasing) { $classification = 'observed-positive-non-decreasing' }
                    elseif ($wentZero) { $classification = 'observed-positive-then-zero' }
                    else { $classification = 'observed-mixed' }
                }
            }
            $perCache[$cache] = [ordered]@{ classification = $classification; series = $series }
        }
        $a2Peers += [ordered]@{ role = $role; caches = $perCache }
    }
    $result.a2 = [ordered]@{
        status = $(if ($snapshotTotal -gt 0) { 'PRESENT' } else { 'UNCOVERED(U1/U2)' })
        peers = $a2Peers
        note = 'Classification is descriptive. Evidence judgement (momus B2): a cache never populated is UNCOVERED(cache-never-populated), not PASS; a positive non-decreasing sequence is the limited cross-floor-retention+no-clean-path observation; it is not a leak verdict.'
    }

    # A3: per-floor windows from the probe realtime clock (realplay.log prefix == frame-times seconds).
    $worldRows = Read-WorldRows -RunDir $RunDir
    $a3Peers = @()
    $a3Status = 'PASS(有限)'
    $observerSamples = @()
    $a3Limitations = @('U4 cleanup instant approximated by enter(N+1) and product World/Accepted rows; joinErrorMs reported per mapped row',
        'U6 GC pause duration not measurable; gcEvents counts adjacent-frame gc0 increments only; gc0/1/2 same-frame counted once',
        'U7 three floors on a random dungeon: cross-floor frame deltas are not an equivalence test')
    foreach ($role in @('A', 'B')) {
        $frames = $framesByPeer[$role].rows
        $markers = $markersByPeer[$role]
        $floorRows = @($floorByPeer[$role].rows)
        $floors = @($floorRows | ForEach-Object { $_.floor } | Sort-Object -Unique)
        if ($floors.Count -eq 0) { $floors = @($markers.enter.Keys | ForEach-Object { [int]($_.Split('/')[1]) } | Sort-Object -Unique) }
        $maxFloor = 0
        if ($floors.Count -gt 0) { $maxFloor = ($floors | Measure-Object -Maximum).Maximum }
        $floorEntries = @()
        foreach ($floor in $floors) {
            $enter = $markers.enter["$role/$floor"]
            $depart = $markers.depart["$role/$floor"]
            $nextEnter = $markers.enter["$role/$($floor + 1)"]
            $passSec = $markers.pass
            $entry = [ordered]@{ floor = $floor; enterSec = $enter; departSec = $depart; nextEnterSec = $nextEnter; passSec = $passSec; windows = [ordered]@{}; notes = @() }
            foreach ($snapshot in @($markers.snapshots | Where-Object { $_.role -eq $role -and $_.floor -eq $floor })) { $observerSamples += $snapshot.snapshotMs }
            $world = @($worldRows | Where-Object { $_.role -eq $role -and $_.floor -eq $floor -and $_.kind -eq ($(if ($role -eq 'A') { 'World' } else { 'Accepted world' })) })
            $cleanSeconds = $null
            if ($world.Count -gt 0) {
                $mapped = Convert-WallClockToSeconds -WorldRow $world[0] -Frames $frames
                if ($null -ne $mapped) { $cleanSeconds = $mapped.seconds; $entry.notes += ("{0} joinErrorMs={1}" -f $world[0].kind, $mapped.joinErrorMs) }
            }
            if ($null -ne $enter) {
                if ($null -ne $depart) {
                    $entry.windows.Wpre = Measure-Window -Frames $frames -From ($depart - 20.0) -To $depart -Name 'Wpre'
                    if ($null -ne $nextEnter) { $entry.windows.Wload = Measure-Window -Frames $frames -From $depart -To $nextEnter -Name 'Wload' }
                    elseif ($floor -eq $maxFloor) { $entry.notes += 'Wload n/a last-floor-no-departure' }
                } else {
                    $entry.notes += 'no PROGRESSION-DEPART-BEGIN (last floor): Wpre/Wload n/a'
                }
                if ($null -ne $nextEnter) {
                    if ($null -ne $cleanSeconds) { $entry.windows.Wpost = Measure-Window -Frames $frames -From $cleanSeconds -To $nextEnter -Name 'Wpost' }
                    else { $entry.notes += 'Wpost UNCOVERED(U4): no joinable World/Accepted row'; $entry.windows.Wpost = [pscustomobject]@{ name = 'Wpost'; status = 'UNCOVERED(U4)' } }
                    $right = $nextEnter
                } else { $right = $passSec }
                $stabFrom = $enter + 10.0
                $stabTo = $enter + 40.0
                if ($null -ne $depart -and ($depart - 5.0) -lt $stabTo) { $stabTo = $depart - 5.0 }
                if ($null -ne $passSec -and $passSec -lt $stabTo) { $stabTo = $passSec - 5.0 }
                if ($stabTo - $stabFrom -lt 15.0) { $entry.notes += 'WINDOW_SHORT(Wstab)' }
                $entry.windows.Wstab = Measure-Window -Frames $frames -From $stabFrom -To $stabTo -Name 'Wstab'
            } else { $entry.notes += 'no PROGRESSION-ENTER marker' }
            $floorEntries += [pscustomobject]$entry
        }
        if ($floorEntries.Count -eq 0) { $a3Status = 'FAIL_DATA' }
        $a3Peers += [ordered]@{ role = $role; floors = $floorEntries; frameRows = $frames.Count }
    }
    if ($frameErrors -gt 0 -or $missingArtifacts.Count -gt 0) { $a3Status = 'FAIL_DATA' }
    $gcEventsTotal = 0
    $gcSameTotal = 0
    $gcMismatchTotal = 0
    foreach ($role in @('A', 'B')) {
        foreach ($frame in $framesByPeer[$role].rows) {
            if ($frame.deltaGc0 -gt 0) { $gcEventsTotal++ }
            if ($frame.deltaGc0 -gt 0 -and $frame.deltaGc1 -gt 0 -and $frame.deltaGc2 -gt 0) { $gcSameTotal++ }
            if ($frame.deltaGc0 -eq 0 -and ($frame.deltaGc1 -gt 0 -or $frame.deltaGc2 -gt 0)) { $gcMismatchTotal++ }
        }
    }
    $gcNote = ''
    if ($gcSameTotal -gt 0) {
        $gcNote = ("gc0/1/2-same-frame: {0} frame(s) increment gc0/gc1/gc2 together; each is counted as one GC event (Boehm shared counter)" -f $gcSameTotal)
    }
    if ($gcMismatchTotal -gt 0) {
        $gcNote = $gcNote + ("; gc-subcounter-without-gc0=" + $gcMismatchTotal)
    }
    $observer = [ordered]@{ count = $observerSamples.Count; flag = 'OK' }
    if ($observerSamples.Count -gt 0) {
        $sortedObserver = [double[]]@($observerSamples | Sort-Object)
        $observer.p50 = Get-Percentile $sortedObserver 50
        $observer.p95 = Get-Percentile $sortedObserver 95
        $observer.max = [math]::Round($sortedObserver[$sortedObserver.Count - 1], 2)
        if ($observer.p95 -gt 5.0 -or $observer.max -gt 20.0) { $observer.flag = 'OBSERVER-OVERHEAD-HIGH' }
    } else { $observer.flag = 'UNCOVERED(no-snapshot-rows)' }
    $result.a3 = [ordered]@{
        status = $a3Status
        peers = $a3Peers
        observer = $observer
        gcEventTotal = $gcEventsTotal
        gc = [ordered]@{ events = $gcEventsTotal; sameFrameEvents = $gcSameTotal; mismatchFrames = $gcMismatchTotal; note = $gcNote }
        limitations = $a3Limitations
        note = 'Window definitions follow the frozen plan: Wpre=[depart-20s,depart], Wload=[depart,enter(N+1)], Wpost=[clean,enter(N+1)], Wstab=[enter+10s,min(enter+40s,depart-5s)] (last floor right bound = PROGRESSION PASS). loading frames stay in their own column, game thresholds use the p-columns as-is.'
    }

    # Verdict: data integrity + snapshot observability only.
    $reasonCodes = @()
    if ($result.dataErrors.Count -gt 0 -or $a3Status -eq 'FAIL_DATA') {
        $result.verdict = 'FAIL_DATA'
    } elseif ($snapshotTotal -eq 0) {
        $result.verdict = 'UNCOVERED(U1/U2)'; $reasonCodes += 'U1'; $reasonCodes += 'U2'
    } else {
        $complete = $true
        foreach ($role in @('A', 'B')) {
            $markers = $markersByPeer[$role]
            $floors = @($floorByPeer[$role].rows | ForEach-Object { $_.floor } | Sort-Object -Unique)
            $maxFloor = 0
            if ($floors.Count -gt 0) { $maxFloor = ($floors | Measure-Object -Maximum).Maximum }
            if ($maxFloor -eq 0) { $maxFloor = (@($markers.snapshots | ForEach-Object { $_.floor }) | Measure-Object -Maximum).Maximum }
            for ($floor = 1; $floor -le $maxFloor; $floor++) {
                $enter = @($markers.snapshots | Where-Object { $_.phase -eq 'enter' -and $_.floor -eq $floor }).Count
                if ($enter -eq 0) { $complete = $false; $reasonCodes += "snapshot-enter-missing($role/$floor)" }
                if ($floor -lt $maxFloor) {
                    $leave = @($markers.snapshots | Where-Object { $_.phase -eq 'leave' -and $_.floor -eq $floor }).Count
                    if ($leave -eq 0) { $complete = $false; $reasonCodes += "snapshot-leave-missing($role/$floor)" }
                }
            }
        }
        if (-not $complete) { $result.verdict = 'UNCOVERED(snapshot-incomplete)'; $reasonCodes += 'snapshot-coverage' }
        else { $result.verdict = 'PASS(有限)' }
    }
    if ($a3Status -ne 'PASS(有限)' -and $result.verdict -eq 'PASS(有限)') { $result.verdict = $a3Status }
    $result.reasonCodes = $reasonCodes
    $result.notes = @('A1/A2 are observation tables; PASS(有限) means the requested tables/series were produced, not that a cache leak or a frame regression was disproved.')
    if ($gcSameTotal -gt 0) { $result.notes += $gcNote }
    if ($worldRows.Count -eq 0) { $result.notes += 'UNCOVERED(U4): no product World/Accepted world rows found in <run>/logs' }
    if ($observerSamples.Count -eq 0) { $result.notes += 'UNCOVERED(observer-overhead): no snapshot rows, snapshotMs not measurable' }
    $result
}

function Write-AnalysisOutput {
    param([object]$Analysis, [string]$OutDir)
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    $jsonPath = Join-Path $OutDir 'retention-analysis.json'
    $Analysis | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $jsonPath -Encoding utf8
    $md = [System.Collections.Generic.List[string]]::new()
    [void]$md.Add('# #274 floor-resource-retention analysis')
    [void]$md.Add('')
    [void]$md.Add(('- run: ' + $Analysis.run))
    [void]$md.Add(('- verdict: **' + $Analysis.verdict + '**'))
    [void]$md.Add(('- generated: ' + $Analysis.generatedAtUtc))
    [void]$md.Add(('- reasonCodes: ' + ($Analysis.reasonCodes -join ', ')))
    [void]$md.Add('')
    [void]$md.Add('## inputs')
    foreach ($role in @('A', 'B')) {
        $peer = $Analysis.inputs.peers[$role]
        [void]$md.Add(("- {0}: frames={1} floors={2} snapshots={3} markerErrors={4}" -f $role, $peer.frames, $peer.floors, $peer.snapshots, $peer.markerErrors))
    }
    [void]$md.Add(('- missing: ' + ($Analysis.inputs.missing -join ', ')))
    [void]$md.Add('')
    [void]$md.Add('## A1 observed snapshot tables (counts / keys / sources)')
    foreach ($peer in $Analysis.a1.peers) {
        [void]$md.Add(('- peer ' + $peer.role + ' snapshots=' + $peer.snapshots.Count))
        foreach ($snapshot in $peer.snapshots) {
            $caches = (@($snapshot.caches.Keys | ForEach-Object { $_ + '=' + $snapshot.caches[$_] }) -join ' ')
            [void]$md.Add(("  - {0} floor={1} frame={2} snapshotMs={3} heapBytes={4} heapSizeBytes={5} gc0={6} caches[{7}]" -f $snapshot.phase, $snapshot.floor, $snapshot.frame, $snapshot.snapshotMs, $snapshot.heapBytes, $snapshot.heapSizeBytes, $snapshot.gc0, $caches))
            $tables = (@($snapshot.tables.Keys | ForEach-Object { $_ + '=' + $(if ($null -eq $snapshot.tables[$_]) { 'missing' } else { $snapshot.tables[$_] }) }) -join ' ')
            [void]$md.Add(('    tables: ' + $tables))
            $keys = (@($snapshot.keys.Keys | ForEach-Object { 'keys.' + $_ + '=' + $(if ($null -eq $snapshot.keys[$_]) { 'keys-unavailable' } else { ($snapshot.keys[$_] -join ',') }) }) -join ' ')
            [void]$md.Add(('    ' + $keys))
            $sources = (@($snapshot.sources.Keys | ForEach-Object { 'src.' + $_ + '=' + $(if ($null -eq $snapshot.sources[$_]) { 'keys-unavailable' } else { ($snapshot.sources[$_] -join ',') }) }) -join ' ')
            [void]$md.Add(('    ' + $sources))
            $ids = (@($snapshot.ids.Keys | ForEach-Object { 'ids.' + $_ + '=' + $(if ($null -eq $snapshot.ids[$_]) { 'keys-unavailable' } else { ($snapshot.ids[$_] -join ',') }) }) -join ' ')
            [void]$md.Add(('    ' + $ids))
        }
    }
    [void]$md.Add('')
    [void]$md.Add('## A2 cache sequences (descriptive)')
    foreach ($peer in $Analysis.a2.peers) {
        foreach ($cache in $cacheNames) {
            $entry = $peer.caches[$cache]
            [void]$md.Add(("- {0} {1}: {2}" -f $peer.role, $cache, $entry.classification))
            foreach ($point in $entry.series) {
                [void]$md.Add(("    - {0} floor={1} count={2} sources={3}" -f $point.phase, $point.floor, $(if ($null -eq $point.count) { 'missing' } else { $point.count }), $(if ($null -eq $point.sources) { 'keys-unavailable' } else { ($point.sources -join ',') })))
            }
        }
    }
    [void]$md.Add('')
    [void]$md.Add('## A3 per-floor windows')
    foreach ($peer in $Analysis.a3.peers) {
        [void]$md.Add(('- peer ' + $peer.role + ' frameRows=' + $peer.frameRows))
        foreach ($floor in $peer.floors) {
            [void]$md.Add(("  - floor {0} enter={1} depart={2} nextEnter={3}" -f $floor.floor, $floor.enterSec, $floor.departSec, $floor.nextEnterSec))
            foreach ($name in @('Wpre', 'Wload', 'Wpost', 'Wstab')) {
                $window = $floor.windows[$name]
                if ($null -eq $window) { continue }
                if ($window.status -ne 'OK') { [void]$md.Add(("    {0}: {1}" -f $name, $window.status)); continue }
                [void]$md.Add(("    {0}: n={1} p50={2} p95={3} p99={4} max={5} >50={6} >100={7} dropped={8} loadingShare={9} gcEvents={10} gcSameFrame={11} gcMismatch={12} heapStart={13} heapEnd={14} heapDelta={15} capacityEnd={16}" -f $name, $window.n, $window.p50, $window.p95, $window.p99, $window.max, $window.over50, $window.over100, $window.dropped, $window.loadingShare, $window.gcEvents, $window.gcSameFrame, $window.gcMismatch, $window.heapStart, $window.heapEnd, $window.heapDelta, $window.capacityEnd))
            }
            foreach ($note in $floor.notes) { [void]$md.Add(('    note: ' + $note)) }
        }
    }
    [void]$md.Add(('- observer snapshotMs: count={0} p50={1} p95={2} max={3} flag={4}' -f $Analysis.a3.observer.count, $Analysis.a3.observer.p50, $Analysis.a3.observer.p95, $Analysis.a3.observer.max, $Analysis.a3.observer.flag))
    [void]$md.Add('')
    [void]$md.Add('## data errors / UNCOVERED / limitations')
    foreach ($errorItem in $Analysis.dataErrors) { [void]$md.Add(('- FAIL_DATA: ' + $errorItem)) }
    foreach ($item in $Analysis.uncovered) { [void]$md.Add(('- UNCOVERED: ' + $item)) }
    foreach ($item in $Analysis.a3.limitations) { [void]$md.Add(('- limitation: ' + $item)) }
    foreach ($note in $Analysis.notes) { [void]$md.Add(('- note: ' + $note)) }
    $mdPath = Join-Path $OutDir 'retention-analysis.md'
    $md | Set-Content -LiteralPath $mdPath -Encoding utf8
    [pscustomobject]@{ json = $jsonPath; markdown = $mdPath }
}

function New-SyntheticPeerRun {
    param([string]$CaseDir, [string]$Role, [hashtable]$Options)
    $peerDir = Join-Path $CaseDir ('native/' + $Role)
    New-Item -ItemType Directory -Force -Path $peerDir | Out-Null
    $baseDate = [DateTimeOffset]::new(2026, 10, 23, 1, 20, 0, [TimeSpan]::FromHours(8))
    $enter = @{ 1 = 10.0; 2 = 120.0; 3 = 220.0 }
    $depart = @{ 1 = 100.0; 2 = 200.0 }
    $pass = 300.0
    $frameTimes = @()
    if (-not ($Options.missingFramePeer -eq $Role)) {
        $ranges = @(@(20.0, 50.0), @(80.0, 100.0), @(100.0, 120.0), @(130.0, 160.0), @(180.0, 200.0), @(200.0, 220.0), @(230.0, 260.0))
        $frameNumber = 0
        $gc0 = 5; $gc1 = 5; $gc2 = 5
        $gcSameAt = $null
        if ($Options.gcSameFrame -and $Role -eq 'A') { $gcSameAt = 25.0 }
        foreach ($range in $ranges) {
            $t = $range[0]
            while ($t -le $range[1]) {
                $frameNumber++
                $d0 = 0; $d1 = 0; $d2 = 0
                if ($null -ne $gcSameAt -and [math]::Abs($t - $gcSameAt) -lt 0.001) { $d0 = 1; $d1 = 1; $d2 = 1; $gc0++; $gc1++; $gc2++ }
                $deltaText = '16.700'
                if ($Options.malformedRow -and $frameNumber -eq 40) { $deltaText = 'NaN-?' }
                $frameTimes += (@($t.ToString('F3', $invariant), $deltaText, [string]$frameNumber, 'False',
                        $baseDate.AddSeconds($t).ToString('o'), $baseDate.AddSeconds($t).ToString('HH:mm:ss.fff'),
                        [string]$gc0, [string]$gc1, [string]$gc2, [string](100000000 + $frameNumber * 1024),
                        [string](200000000 + $frameNumber * 2048)) -join ([char]9))
                $t += 0.05
            }
        }
        [IO.File]::WriteAllLines((Join-Path $peerDir 'frame-times.tsv'), (@($frameHeader) + $frameTimes))
    }

    $floorLines = @($floorHeader)
    foreach ($floor in @(1, 2, 3)) {
        $cells = @($Role, [string]$floor, [string]$floor, 'False', 'True',
            $baseDate.AddSeconds($enter[$floor]).ToString('o'), $baseDate.AddSeconds($enter[$floor]).ToString('o'),
            'FINGERPRINT', 'FINGERPRINT', 'DUNGEON', 'DUNGEON', '100', '0', '100', '0', '20',
            'arrived=True fingerprints=True dungeonSha=True timing=True readyDelta=True', 'True')
        $floorLines += ($cells -join ([char]9))
    }
    [IO.File]::WriteAllLines((Join-Path $peerDir 'floor-progression.tsv'), $floorLines)

    $lines = [System.Collections.Generic.List[string]]::new()
    $addMarker = { param($seconds, $text) $lines.Add($seconds.ToString('0.00', $invariant) + ' ' + $text) }
    $addHeap = { param($seconds, $phase, $floor) $lines.Add($seconds.ToString('0.00', $invariant) + ' HEAP-COMPOSITION phase=' + $phase + ' floor=' + $floor + ' role=' + $Role + ' heapMB=120 scanKB=5 gc=0 objects=500 replicaEnemies=5 etgmHelpers=3 projectiles=60 replicaProjectiles=4 actors=20 renderers=80 animators=40') }
    $addSnapshot = {
        param($seconds, $phase, $floor)
        $em = 1 + [math]::Min($floor, 3)
        $goop = 1 + [math]::Floor(($floor - 1) / 2)
        $tables = @()
        foreach ($name in $snapshotTables.Keys) {
            $value = 0
            switch ($name) {
                'remoteProjectiles' { $value = $floor + 2 }
                'hostProjectiles' { $value = $floor }
                'watchedProjectiles' { $value = $floor + 2 }
                'enemyBulletTemplates' { $value = $floor + 1 }
                'descriptorCatalog' { $value = $floor }
                'ownerResourceKeys' { $value = $floor }
                'goopDefinitions' { $value = $floor }
                'goopDefinitionIndex' { $value = $floor }
            }
            $tables += ($name + '=' + $value)
        }
        $bias = if ($phase -eq 'leave') { 1000 } else { 2000 }
        $keys = 'keys.enemyBulletTemplates=k' + $floor + 'a,k' + $floor + 'b keys.descriptorCatalog=d' + $floor + ' keys.remoteProjectiles=' + (100 + $floor) + ',' + (101 + $floor) + ' keys.hostProjectiles=' + (200 + $floor) + ',' + (201 + $floor) + ' keys.ownerResourceKeys=' + (700 + $floor)
        $ids = 'ids.pendingProjectiles=' + ($bias + $floor) + ' ids.removedProjectileIds=' + ($bias + 10 + $floor) + ' ids.hostProjectileIds=' + ($bias + 20 + $floor) + ' ids.lateCreateProjectileIds=' + ($bias + 30 + $floor) + ' ids.lateCreateProjectileOrder=' + ($bias + 40 + $floor)
        $text = 'RESOURCE-SNAPSHOT phase=' + $phase + ' floor=' + $floor + ' role=' + $Role + ' frame=' + (100 + $floor) +
            ' enemyTemplateCache=' + $em + ' GoopDefinitionCache=' + $goop + ' ' + ($tables -join ' ') + ' ' + $keys + ' ' + $ids +
            ' src.enemyTemplateCache=GUID-A,GUID-B src.GoopDefinitionCache=goopA snapshotMs=1.20 heapBytes=104857600 heapSizeBytes=209715200 gc0=5'
        $lines.Add($seconds.ToString('0.00', $invariant) + ' ' + $text)
    }
    & $addMarker 10.00 ("PROGRESSION-ENTER floor=1 role=" + $Role)
    & $addHeap 10.01 'enter' 1
    & $addSnapshot 10.02 'enter' 1
    & $addMarker 99.90 ("HEAPPLACEHOLDER")
    & $addSnapshot 99.90 'leave' 1
    & $addMarker 100.00 ("PROGRESSION-DEPART-BEGIN floor=1 role=" + $Role + " kind=elevator object=Elevator spawn=(0.0, 0.0, 0.0)")
    & $addMarker 120.00 ("PROGRESSION-ENTER floor=2 role=" + $Role)
    & $addHeap 120.01 'enter' 2
    & $addSnapshot 120.02 'enter' 2
    & $addSnapshot 199.90 'leave' 2
    & $addMarker 200.00 ("PROGRESSION-DEPART-BEGIN floor=2 role=" + $Role + " kind=elevator object=Elevator spawn=(0.0, 0.0, 0.0)")
    & $addMarker 220.00 ("PROGRESSION-ENTER floor=3 role=" + $Role)
    & $addHeap 220.01 'enter' 3
    & $addSnapshot 220.02 'enter' 3
    & $addMarker 300.00 'PROGRESSION PASS floors=3'
    if ($Options.noSnapshots) {
        $filtered = @($lines | Where-Object { $_ -notmatch 'RESOURCE-SNAPSHOT' -and $_ -notmatch 'HEAPPLACEHOLDER' })
    } else {
        $filtered = @($lines | Where-Object { $_ -notmatch 'HEAPPLACEHOLDER' })
    }
    [IO.File]::WriteAllLines((Join-Path $peerDir 'realplay.log'), $filtered)
}

function New-SyntheticRun {
    param([string]$CaseDir, [hashtable]$Options)
    New-Item -ItemType Directory -Force -Path (Join-Path $CaseDir 'logs') | Out-Null
    New-SyntheticPeerRun -CaseDir $CaseDir -Role 'A' -Options $Options
    New-SyntheticPeerRun -CaseDir $CaseDir -Role 'B' -Options $Options
    $baseDate = [DateTimeOffset]::new(2026, 10, 23, 1, 20, 0, [TimeSpan]::FromHours(8))
    $cleanSeconds = @{ 1 = 100.0; 2 = 200.0; 3 = 220.0 }
    $hostLines = @()
    $clientLines = @()
    foreach ($floor in @(1, 2, 3)) {
        $stamp = $baseDate.AddSeconds($cleanSeconds[$floor]).ToString('HH:mm:ss.fff')
        $hostLines += ('{0} World {1} destination=Test_Floor_{1}' -f $stamp, $floor)
        $clientLines += ('{0} Accepted world {1} destination=Test_Floor_{1}' -f $stamp, $floor)
    }
    [IO.File]::WriteAllLines((Join-Path $CaseDir 'logs/A-player.log'), $hostLines)
    [IO.File]::WriteAllLines((Join-Path $CaseDir 'logs/B-player.log'), $clientLines)
}

function Invoke-SelfTest {
    param([string]$OutDir)
    $cases = @(
        [pscustomobject]@{ name = 'clean'; options = @{}; expectVerdict = 'PASS(有限)'; check = 'clean' },
        [pscustomobject]@{ name = 'missing-frame'; options = @{ missingFramePeer = 'B' }; expectVerdict = 'FAIL_DATA'; check = 'verdict' },
        [pscustomobject]@{ name = 'gc-same-frame'; options = @{ gcSameFrame = $true }; expectVerdict = 'PASS(有限)'; check = 'gc' },
        [pscustomobject]@{ name = 'no-snapshot'; options = @{ noSnapshots = $true }; expectVerdict = 'UNCOVERED(U1/U2)'; check = 'uncovered' },
        [pscustomobject]@{ name = 'malformed-row'; options = @{ malformedRow = $true }; expectVerdict = 'FAIL_DATA'; check = 'verdict' }
    )
    $report = [ordered]@{ schema = 1; ticket = 274; mode = 'floor-resource-retention-selftest'; generatedAtUtc = (Get-Date).ToUniversalTime().ToString('o'); cases = @(); verdict = 'FAIL' }
    $allPass = $true
    foreach ($case in $cases) {
        $caseDir = Join-Path $OutDir ('selftest/' + $case.name)
        New-Item -ItemType Directory -Force -Path $caseDir | Out-Null
        New-SyntheticRun -CaseDir $caseDir -Options $case.options
        $analysis = Invoke-RetentionAnalysis -RunDir $caseDir -OutDir (Join-Path $caseDir 'analysis')
        Write-AnalysisOutput -Analysis $analysis -OutDir (Join-Path $caseDir 'analysis') | Out-Null
        $pass = $false
        $detail = ''
        switch ($case.check) {
            'clean' {
                $first = $analysis.a1.peers[0].snapshots[0]
                $idsOk = ($null -ne $first.ids.pendingProjectiles)
                $ownerOk = ($null -ne $first.keys.ownerResourceKeys)
                $pass = ($analysis.verdict -eq $case.expectVerdict) -and ($analysis.a1.peers[0].snapshots.Count -eq 5) -and
                    ($analysis.a3.peers[0].floors.Count -eq 3) -and $idsOk -and $ownerOk
                $detail = ("verdict={0} snapshotsA={1} floorsA={2} idsPending={3} ownerKeys={4}" -f $analysis.verdict, $analysis.a1.peers[0].snapshots.Count, $analysis.a3.peers[0].floors.Count, $idsOk, $ownerOk)
            }
            'gc' {
                $same = $analysis.a3.gc.sameFrameEvents
                $pass = ($analysis.verdict -eq $case.expectVerdict) -and ($same -eq 1) -and ($analysis.a3.gc.note -match 'same-frame')
                $detail = ("verdict={0} gcSameFrameEvents={1} gcEvents={2} note={3}" -f $analysis.verdict, $same, $analysis.a3.gc.events, $analysis.a3.gc.note)
            }
            'uncovered' {
                $pass = ($analysis.verdict -eq $case.expectVerdict) -and ($analysis.reasonCodes -contains 'U1') -and ($analysis.reasonCodes -contains 'U2')
                $detail = ("verdict={0} reasonCodes={1}" -f $analysis.verdict, ($analysis.reasonCodes -join ','))
            }
            default {
                $pass = ($analysis.verdict -eq $case.expectVerdict)
                $detail = ("verdict={0} dataErrors={1}" -f $analysis.verdict, ($analysis.dataErrors -join '; '))
            }
        }
        if (-not $pass) { $allPass = $false }
        $report.cases += [ordered]@{ name = $case.name; expected = $case.expectVerdict; actual = $analysis.verdict; pass = $pass; detail = $detail }
    }
    $report.verdict = $(if ($allPass) { 'PASS' } else { 'FAIL' })
    $report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $OutDir 'selftest-result.json') -Encoding utf8
    [Console]::WriteLine(("floor-resource-retention analyzer selftest: {0} ({1})" -f $report.verdict, ($report.cases | ForEach-Object { $_.name + '=' + $_.pass } | Sort-Object | Join-String -Separator ',')))
    if ($allPass) { return 0 } else { return 1 }
}

if (-not $SelfTest -and [string]::IsNullOrEmpty($Run)) { throw 'Run is required unless -SelfTest.' }
if ([string]::IsNullOrEmpty($Out)) { throw 'Out is required.' }
$Out = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $Root 'build')) + [IO.Path]::DirectorySeparatorChar
if (-not $Out.StartsWith($buildRoot, [StringComparison]::OrdinalIgnoreCase)) { throw "Out must be under $buildRoot" }
if (Test-Path -LiteralPath $Out) { throw 'Out must be a fresh path; it already exists.' }
$ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Out has a reparse ancestor.' }
    $ancestor = $ancestor.Parent
}
New-Item -ItemType Directory -Force -Path $Out | Out-Null

if ($SelfTest) {
    $code = Invoke-SelfTest -OutDir $Out
    exit $code
}
$analysis = Invoke-RetentionAnalysis -RunDir ([IO.Path]::GetFullPath($Run)) -OutDir $Out
$paths = Write-AnalysisOutput -Analysis $analysis -OutDir $Out
Write-Output ("floor-resource-retention analysis: verdict={0} json={1} md={2}" -f $analysis.verdict, $paths.json, $paths.markdown)
exit 0
