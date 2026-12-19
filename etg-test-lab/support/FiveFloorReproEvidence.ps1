#requires -Version 7.0
# #245 lane-245-b1: five-floor repro evidence reader for the floor-progression fixture.
#
# Dot-sourced by tests/test_floor_progression_native.ps1 (additive case-result fields; PASS/FAIL,
# argv, timeout formula and camera view are untouched) and by the offline harness
# tests/test_floor_progression_repro_criteria.ps1 (G1-G3).
#
# Contract:
#   * read-only: the only file operations are bounded reads; nothing is written or launched;
#   * never ends the caller: every failure path returns the evidence object with a degraded verdict,
#     a missingSources entry and/or a verdictDetail entry; the caller's own error text is preserved;
#   * frozen keys below are the lane-b1 plan section 3 (R2/R3) declarations. They are comparison
#     inputs, not tunable tolerances: a run may not widen them (75 s room deadline, 70..80 s window).
#
# Sources, in this order per role (native run layout):
#   <NativeRun>/<role>/realplay.log -> player.log -> BepInEx/LogOutput.log ->
#   BepInEx/plugins/etgm_logs/*.log -> any other *.log in the role directory
#   (a missing realplay.log/player.log falls back to realplay.log.txt/player.log.txt: fixtures carry
#    .txt names because .gitignore ignores *.log, see tests/fixtures/five-floor-repro/README.md)
#   (the last step only exists so a self-contained fixture can keep a verbatim excerpt under a
#    descriptive file name; a real run keeps realplay.log / player.log there).
# Runner context (exception text) is read from -RunnerLogPath, <NativeRun>/runner.log,
# <NativeRun>/../runner.log and <NativeRun>/<role>/done.txt.
#
# Frozen readouts (plan section 3, R2/R3):
#   run seed 892748981; floor4 seed 892780657 rooms=25; settled FLOOR-FINGERPRINT
#   (rooms=25 and loading=1, last per role) layout=95FF9A49; route adjacency
#   Hollow_Wizards_First_Rule_001 -> Connector_SpookyCatacomb_002; egress Exit_Room_Basic;
#   failure = COMBAT-WALK-FAILED reason=room-deadline with room=source room (Wizards) and
#   target=goal room (Connector), deadline 75 s, and the 75 s window measured as the seconds
#   delta between the last floor4 COMBAT-ROOM line naming the target room and the failure line.
#   receipt.failureElapsedMs is the whole approach-leg duration and is recorded as elapsedMsLeg
#   only (never used as the 75 s window).
#   DUNGEON-LAYOUT sha is recorded per role but is never an equality key (it carries runtime
#   fields such as LoopGuid; 238/253/regression shas differ under identical seed/rooms/fingerprint).
#
# Verdict precedence (each run gets exactly one; see README for the offline cases):
#   1. observed-but-different precondition key            -> UNCOVERED (repro-precondition-mismatch)
#   2. target-leg COMBAT-WALK-WARP / COMBAT-ROUTE-NOSKIP / COMBAT-ROUTE-EXHAUSTED, or a floor4
#      route that reached floor4 but has no target room   -> BYPASSED
#   3. complete failure signature                        -> FAIL_SIGNATURE
#   4. complete acceptance evidence                      -> PASS_ACCEPTANCE
#   5. runner timeout / heartbeat stop                    -> ENV
#   6. failure claimed but no complete signature line     -> INVALID
#   7. otherwise                                          -> UNCOVERED
# Missing (not observed) precondition keys are recorded in reproPrecondition.reasons but do not
# relabel a complete failure signature; observed-but-different keys do (plan R2).

$script:FiveFloorDeclared = [ordered]@{
    schema = 1
    runSeed = 892748981
    floor4 = 4
    floor4Seed = 892780657
    floor4Rooms = 25
    floor4Fingerprint = '95FF9A49'
    floors = 5
    departures = 4
    routeFrom = 'Hollow_Wizards_First_Rule_001'
    routeTo = 'Connector_SpookyCatacomb_002'
    egress = 'Exit_Room_Basic'
    failureKind = 'walk-room-deadline'
    failurePhase = 'boss-approach'
    deadlineSeconds = 75
    windowMinSeconds = 70.0
    windowMaxSeconds = 80.0
    stop = '(168.5, 112.1)'
    nextPoint = '(168.5, 111.5)'
    maxLinesPerSource = 400000
    maxBytesPerSource = 134217728
}

function ConvertFrom-FiveFloorKeyValues {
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

function Get-FiveFloorSeconds {
    [CmdletBinding()]
    param([string]$Line)
    if ([string]::IsNullOrWhiteSpace($Line)) { return $null }
    $match = [regex]::Match($Line, '^(?<seconds>\d+(?:\.\d+)?)\s')
    if ($match.Success) {
        return [double]::Parse($match.Groups['seconds'].Value, [Globalization.CultureInfo]::InvariantCulture)
    }
    return $null
}

function Read-FiveFloorLogSource {
    [CmdletBinding()]
    param([string]$Path, [string]$Role, [string]$Kind)
    $source = [ordered]@{
        role = $Role; kind = $Kind; path = ''; present = $false; readable = $false
        bytes = 0; scannedLines = 0; keptLines = 0; truncated = $false; reason = ''
        lines = @()
    }
    if ([string]::IsNullOrWhiteSpace($Path)) { $source.reason = 'empty-path'; return [pscustomobject]$source }
    try { $source.path = [IO.Path]::GetFullPath($Path) } catch { $source.reason = 'invalid-path'; return [pscustomobject]$source }
    try {
        if (-not (Test-Path -LiteralPath $source.path -PathType Leaf)) { $source.reason = 'missing'; return [pscustomobject]$source }
        $source.present = $true
        $info = [IO.FileInfo]::new($source.path)
        $source.bytes = $info.Length
        if ($info.Length -gt $script:FiveFloorDeclared.maxBytesPerSource) {
            $source.truncated = $true; $source.reason = 'size-cap'
            return [pscustomobject]$source
        }
        $pattern = 'COMBAT-|PROGRESSION|FULLRUN boss-egress|DUNGEON-LAYOUT|FLOOR-FINGERPRINT|PROBE_FAILED|TIMEDOUT|UNRESPONSIVE|FRAME_HEARTBEAT'
        $kept = [Collections.Generic.List[object]]::new()
        $index = 0
        foreach ($line in [IO.File]::ReadLines($source.path)) {
            $index++
            if ($index -gt $script:FiveFloorDeclared.maxLinesPerSource) {
                $source.truncated = $true; $source.reason = 'line-cap'; break
            }
            if ($line -notmatch $pattern) { continue }
            $kept.Add([pscustomobject]@{ number = $index; text = $line; seconds = (Get-FiveFloorSeconds $line) })
        }
        $source.scannedLines = $index
        $source.keptLines = $kept.Count
        $source.lines = @($kept)
        $source.readable = $true
    } catch {
        $source.readable = $false
        $source.reason = 'read-failed'
    }
    return [pscustomobject]$source
}

function Get-FiveFloorRoleLogSources {
    [CmdletBinding()]
    param([string]$NativeRun, [string]$Role)
    $sources = [Collections.Generic.List[object]]::new()
    $roleDir = ''
    try { $roleDir = [IO.Path]::GetFullPath((Join-Path $NativeRun $Role)) } catch { return @() }
    $candidates = [Collections.Generic.List[object]]::new()
    # A real run keeps realplay.log / player.log. Fixtures keep the same excerpts as *.log.txt because
    # .gitignore ignores *.log; the .txt fallback is only used when the plain name is absent, so a real
    # run never gains a phantom source and a fixture never reports the plain name as missing.
    foreach ($name in @('realplay.log', 'player.log')) {
        $plain = Join-Path $roleDir $name
        $text = Join-Path $roleDir ($name + '.txt')
        $plainExists = Test-Path -LiteralPath $plain -PathType Leaf
        $textExists = Test-Path -LiteralPath $text -PathType Leaf
        if ($plainExists -or -not $textExists) {
            $candidates.Add([pscustomobject]@{ kind = $name; path = $plain })
        }
        if ($textExists) {
            $candidates.Add([pscustomobject]@{ kind = ($name + '.txt'); path = $text })
        }
    }
    $candidates.Add([pscustomobject]@{ kind = 'BepInEx/LogOutput.log'; path = (Join-Path $roleDir 'BepInEx/LogOutput.log') })
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($candidate in $candidates) { $null = $seen.Add($candidate.path) }
    try {
        $pluginDir = Join-Path $roleDir 'BepInEx/plugins/etgm_logs'
        if (Test-Path -LiteralPath $pluginDir -PathType Container) {
            foreach ($file in @(Get-ChildItem -LiteralPath $pluginDir -File -Filter '*.log' -ErrorAction SilentlyContinue | Sort-Object Name)) {
                $candidates.Add([pscustomobject]@{ kind = ('BepInEx/plugins/etgm_logs/' + $file.Name); path = $file.FullName })
            }
        }
        if (Test-Path -LiteralPath $roleDir -PathType Container) {
            foreach ($file in @(Get-ChildItem -LiteralPath $roleDir -File -Filter '*.log' -ErrorAction SilentlyContinue | Sort-Object Name)) {
                $full = $file.FullName
                if ($seen.Add($full)) {
                    $candidates.Add([pscustomobject]@{ kind = ('role-dir/' + $file.Name); path = $full })
                }
            }
        }
    } catch {
        # A directory that cannot be enumerated simply contributes no extra sources.
    }
    foreach ($candidate in $candidates) {
        $sources.Add((Read-FiveFloorLogSource -Path $candidate.path -Role $Role -Kind $candidate.kind))
    }
    return @($sources)
}

function Get-FiveFloorTsvSummary {
    [CmdletBinding()]
    param([string]$Path)
    $summary = [ordered]@{
        present = $false; rows = 0; passedRows = 0; role = ''
        floor4Fingerprint = ''; floor4Passed = $false; malformed = $false
    }
    if ([string]::IsNullOrWhiteSpace($Path)) { return [pscustomobject]$summary }
    try {
        if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return [pscustomobject]$summary }
        $summary.present = $true
        $lines = @([IO.File]::ReadAllLines($Path))
        if ($lines.Count -lt 2) { return [pscustomobject]$summary }
        $names = @($lines[0] -split ([char]9))
        $index = @{}
        for ($i = 0; $i -lt $names.Count; $i++) { $index[$names[$i]] = $i }
        foreach ($required in @('role','floor','fingerprint','passed')) {
            if (-not $index.ContainsKey($required)) { $summary.malformed = $true; return [pscustomobject]$summary }
        }
        for ($r = 1; $r -lt $lines.Count; $r++) {
            if ([string]::IsNullOrWhiteSpace($lines[$r])) { continue }
            $cells = @($lines[$r] -split ([char]9))
            if ($cells.Count -ne $names.Count) { $summary.malformed = $true; continue }
            $summary.rows++
            if ($cells[$index['passed']] -eq 'True') { $summary.passedRows++ }
            if ($cells[$index['floor']] -eq '4') {
                $summary.floor4Fingerprint = $cells[$index['fingerprint']]
                $summary.floor4Passed = ($cells[$index['passed']] -eq 'True')
                $summary.role = $cells[$index['role']]
            }
        }
    } catch {
        $summary.malformed = $true
    }
    return [pscustomobject]$summary
}

function Get-FiveFloorOrderedRoute {
    [CmdletBinding()]
    param([object[]]$Items)
    $byStep = [ordered]@{}
    if ($null -eq $Items) { return @() }
    foreach ($item in $Items) {
        $key = [string]$item.step
        if (-not $byStep.Contains($key)) { $byStep[$key] = $item }
    }
    $ordered = [Collections.Generic.List[object]]::new()
    foreach ($value in $byStep.Values) { $ordered.Add($value) }
    return @($ordered | Sort-Object { [int]$_.step })
}

function Test-FiveFloorRouteAdjacency {
    [CmdletBinding()]
    param([object[]]$OrderedRoute)
    if ($null -eq $OrderedRoute) { return $false }
    for ($i = 0; $i -lt ($OrderedRoute.Count - 1); $i++) {
        $current = $OrderedRoute[$i]
        $next = $OrderedRoute[$i + 1]
        if ($current.name -ceq $script:FiveFloorDeclared.routeFrom -and
            $next.name -ceq $script:FiveFloorDeclared.routeTo -and
            ([int]$next.step -eq ([int]$current.step + 1))) {
            return $true
        }
    }
    return $false
}

function Get-FiveFloorReproEvidence {
    [CmdletBinding()]
    param(
        [string]$NativeRun,
        [string]$Out,
        [int]$ChildExit = 0,
        [string]$RunnerLogPath = ''
    )
    $D = $script:FiveFloorDeclared
    $evidence = [ordered]@{
        schema = 1
        helperVersion = 'lane-245-b1'
        generatedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
        nativeRun = ''
        out = ''
        childExit = $ChildExit
        missingSources = @()
        sources = @()
        runSeed = $null
        floor4Seed = $null
        floor4Rooms = $null
        floor4Fingerprint = ''
        floor4FingerprintVariants = @()
        floor4Scene = ''
        floor4Sha = [ordered]@{ A = ''; B = '' }
        floor4Route = @()
        floor4RouteNames = [ordered]@{ A = @(); B = @() }
        routeAdjacent = [ordered]@{ A = $false; B = $false }
        egress = ''
        egressSource = ''
        warpEvents = @()
        warpEventsAll = @()
        warpCount = 0
        routeNoskip = @()
        routeExhausted = @()
        routeReroute = @()
        floorsReached = 0
        resultStatus = ''
        resultFloorProgression = $false
        resultProgressionFloors = 0
        tsv = [ordered]@{ A = $null; B = $null }
        progressionPassLine = ''
        progressionFailLine = ''
        floor4Depart = [ordered]@{ A = $false; B = $false }
        failureClaimed = $false
        acceptanceComplete = $false
        envMarker = $false
        failureSignature = $null
        reproPrecondition = $null
        verdict = 'INVALID'
        verdictDetail = @()
    }
    try {
        $missing = [Collections.Generic.List[string]]::new()
        $native = ''
        if (-not [string]::IsNullOrWhiteSpace($NativeRun)) {
            try { $native = [IO.Path]::GetFullPath($NativeRun) } catch { $native = '' }
        }
        $evidence.nativeRun = $native
        $outDir = ''
        if (-not [string]::IsNullOrWhiteSpace($Out)) {
            try { $outDir = [IO.Path]::GetFullPath($Out) } catch { $outDir = '' }
        }
        $evidence.out = $outDir
        $nativePresent = $false
        if ($native -ne '') { $nativePresent = Test-Path -LiteralPath $native -PathType Container }
        if (-not $nativePresent) { $missing.Add('native-run:missing') }

        $roleSources = [ordered]@{ A = @(); B = @() }
        $sourceRecords = [Collections.Generic.List[object]]::new()
        $roleLines = [ordered]@{ A = @(); B = @() }
        foreach ($role in @('A','B')) {
            $sources = @()
            if ($nativePresent) { $sources = @(Get-FiveFloorRoleLogSources -NativeRun $native -Role $role) }
            $roleSources[$role] = $sources
            foreach ($source in $sources) {
                $sourceRecords.Add($source)
                if ($source.kind -in @('realplay.log','player.log','BepInEx/LogOutput.log')) {
                    if (-not $source.present) { $missing.Add(($role + '/' + $source.kind + ':missing')) }
                    elseif (-not $source.readable) { $missing.Add(($role + '/' + $source.kind + ':unreadable')) }
                }
            }
            $list = [Collections.Generic.List[object]]::new()
            $seen = [Collections.Generic.HashSet[string]]::new()
            foreach ($source in $sources) {
                if (-not $source.readable) { continue }
                foreach ($line in $source.lines) {
                    $key = $role + '|' + $line.text
                    if (-not $seen.Add($key)) { continue }
                    $list.Add([pscustomobject]@{
                        role = $role; sourceKind = $source.kind; number = $line.number
                        text = $line.text; seconds = $line.seconds; floor = 0; index = $list.Count
                    })
                }
            }
            $roleLines[$role] = @($list)
        }
        $evidence.sources = @($sourceRecords | ForEach-Object {
            [ordered]@{ role = $_.role; kind = $_.kind; path = $_.path; present = $_.present
                readable = $_.readable; bytes = $_.bytes; scannedLines = $_.scannedLines
                keptLines = $_.keptLines; truncated = $_.truncated; reason = $_.reason }
        })

        $layouts = [Collections.Generic.List[object]]::new()
        $fingerprints = [Collections.Generic.List[object]]::new()
        $rooms = [Collections.Generic.List[object]]::new()
        $progressFloors = [Collections.Generic.List[object]]::new()
        $departs = [Collections.Generic.List[object]]::new()
        $walkFailed = [Collections.Generic.List[object]]::new()
        $warps = [Collections.Generic.List[object]]::new()
        $stalls = [Collections.Generic.List[object]]::new()
        $noskip = [Collections.Generic.List[object]]::new()
        $exhausted = [Collections.Generic.List[object]]::new()
        $reroute = [Collections.Generic.List[object]]::new()
        $egress = [Collections.Generic.List[object]]::new()
        $failLines = [Collections.Generic.List[object]]::new()
        $passLines = [Collections.Generic.List[object]]::new()

        foreach ($role in @('A','B')) {
            $currentFloor = 0
            foreach ($line in $roleLines[$role]) {
                $text = $line.text
                if ($text -match 'DUNGEON-LAYOUT (?<kind>CAPTURE|REPLAY) floor=(?<floor>\d+) seed=(?<seed>\d+) rooms=(?<rooms>\d+) bytes=(?<bytes>\d+) sha=(?<sha>[0-9A-Fa-f]+)') {
                    $layouts.Add([pscustomobject]@{
                        role = $role; kind = $Matches['kind']; floor = [int]$Matches['floor']
                        seed = [long]$Matches['seed']; rooms = [int]$Matches['rooms']
                        bytes = [long]$Matches['bytes']; sha = $Matches['sha']; source = $line.sourceKind
                    })
                    continue
                }
                if ($text -match 'FLOOR-FINGERPRINT end=(?<end>host|client) floor=(?<floor>\d+) scene=(?<scene>\S+) seed=(?<seed>\d+) index=(?<index>\d+) foyer=(?<foyer>\d) loading=(?<loading>\d) rooms=(?<rooms>\d+) layout=(?<layout>[0-9A-Fa-f]{8})') {
                    $fingerprints.Add([pscustomobject]@{
                        role = $role; end = $Matches['end']; floor = [int]$Matches['floor']
                        scene = $Matches['scene']; seed = [long]$Matches['seed']
                        index = [int]$Matches['index']; foyer = [int]$Matches['foyer']
                        loading = [int]$Matches['loading']; rooms = [int]$Matches['rooms']
                        layout = $Matches['layout']; source = $line.sourceKind; text = $text
                    })
                    continue
                }
                if ($text -match 'COMBAT-ROOM floor=(?<floor>\d+) step=(?<step>\d+) name=(?<name>\S+) category=(?<category>\S+)') {
                    $currentFloor = [int]$Matches['floor']
                    $rooms.Add([pscustomobject]@{
                        role = $role; floor = $currentFloor; step = [int]$Matches['step']
                        name = $Matches['name']; category = $Matches['category']
                        seconds = $line.seconds; source = $line.sourceKind
                    })
                    continue
                }
                if ($text -match 'PROGRESSION-ENTER floor=(?<floor>\d+)') {
                    $currentFloor = [int]$Matches['floor']
                    continue
                }
                if ($text -match 'PROGRESSION-FLOOR floor=(?<floor>\d+) role=(?<role>\S+) passed=(?<passed>\w+).*fingerprint=(?<fingerprint>[0-9A-Fa-f]{8}) peerFingerprint=(?<peer>[0-9A-Fa-f]{8}) sha=(?<sha>[0-9A-Fa-f]+) peerSha=(?<peerSha>[0-9A-Fa-f]+)') {
                    $currentFloor = [int]$Matches['floor']
                    $progressFloors.Add([pscustomobject]@{
                        role = $role; floor = [int]$Matches['floor']; passed = ($Matches['passed'] -eq 'True')
                        fingerprint = $Matches['fingerprint']; peerFingerprint = $Matches['peer']
                        sha = $Matches['sha']; peerSha = $Matches['peerSha']; text = $text
                    })
                    continue
                }
                if ($text -match 'PROGRESSION-DEPART floor=(?<floor>\d+) role=(?<role>\S+) kind=(?<kind>\S+)') {
                    $currentFloor = [int]$Matches['floor']
                    $departs.Add([pscustomobject]@{ role = $role; floor = [int]$Matches['floor']; kind = $Matches['kind'] })
                    continue
                }
                if ($text -match 'PROGRESSION-FAIL floor=(?<floor>\d+) reason=(?<reason>\S+)') {
                    $currentFloor = [int]$Matches['floor']
                    $failLines.Add([pscustomobject]@{ role = $role; floor = [int]$Matches['floor']; reason = $Matches['reason']; text = $text })
                    continue
                }
                if ($text -match 'PROGRESSION PASS floors=(?<floors>\d+) departures=(?<departures>\d+)') {
                    $passLines.Add([pscustomobject]@{ role = $role; floors = [int]$Matches['floors']; departures = [int]$Matches['departures']; text = $text })
                    continue
                }
                if ($text -match 'FULLRUN boss-egress (?<verdict>PASS|ENTRY|FAIL) floor=(?<floor>\d+) from=(?<from>\S+) to=(?<to>\S+)') {
                    $egress.Add([pscustomobject]@{ role = $role; verdict = $Matches['verdict']; floor = [int]$Matches['floor']; from = $Matches['from']; to = $Matches['to'] })
                    continue
                }
                if ($text -match 'COMBAT-WALK-FAILED (?<detail>.*)$') {
                    $walkFailed.Add([pscustomobject]@{
                        role = $role; floor = $currentFloor; seconds = $line.seconds
                        detail = $Matches['detail']; text = $text; source = $line.sourceKind
                    })
                    continue
                }
                if ($text -match 'COMBAT-WALK-WARP room=(?<room>\S+) from=(?<from>\([^)]*\)) to=(?<to>\([^)]*\)) goal=(?<goal>\([^)]*\)) reason=(?<reason>\S+) seconds=(?<stallSeconds>[\d.]+) warps=(?<warps>\d+)') {
                    $warps.Add([pscustomobject]@{
                        role = $role; floor = $currentFloor; lineSeconds = $line.seconds
                        room = $Matches['room']; from = $Matches['from']; to = $Matches['to']
                        goal = $Matches['goal']; reason = $Matches['reason']
                        stuckSeconds = $Matches['stallSeconds']; warps = [int]$Matches['warps']
                        text = $text; targetLeg = $false
                    })
                    continue
                }
                if ($text -match 'COMBAT-WALK-STALL(?<kind>-[A-Z]+)? (?<detail>.*)$') {
                    $stalls.Add([pscustomobject]@{
                        role = $role; floor = $currentFloor; kind = $Matches['kind']
                        detail = $Matches['detail']; text = $text; seconds = $line.seconds
                    })
                    continue
                }
                if ($text -match 'COMBAT-ROUTE-NOSKIP ') { $noskip.Add([pscustomobject]@{ role = $role; floor = $currentFloor; text = $text }); continue }
                if ($text -match 'COMBAT-ROUTE-EXHAUSTED ') { $exhausted.Add([pscustomobject]@{ role = $role; floor = $currentFloor; text = $text }); continue }
                if ($text -match 'COMBAT-ROUTE-REROUTE ') { $reroute.Add([pscustomobject]@{ role = $role; floor = $currentFloor; text = $text }); continue }
            }
        }

        # ---------------------------------------------------------------- floor4 identity
        $layoutA = @($layouts | Where-Object { $_.role -eq 'A' -and $_.floor -eq $D.floor4 }) | Select-Object -Last 1
        $layoutB = @($layouts | Where-Object { $_.role -eq 'B' -and $_.floor -eq $D.floor4 }) | Select-Object -Last 1
        $layoutAny = $layoutA
        if ($null -eq $layoutAny) { $layoutAny = $layoutB }
        if ($null -ne $layoutAny) {
            $evidence.floor4Seed = $layoutAny.seed
            $evidence.floor4Rooms = $layoutAny.rooms
        }
        if ($null -ne $layoutA) { $evidence.floor4Sha.A = $layoutA.sha }
        if ($null -ne $layoutB) { $evidence.floor4Sha.B = $layoutB.sha }

        $fpA = @($fingerprints | Where-Object { $_.role -eq 'A' -and $_.floor -eq $D.floor4 })
        $fpB = @($fingerprints | Where-Object { $_.role -eq 'B' -and $_.floor -eq $D.floor4 })
        $settledA = @($fpA | Where-Object { $_.rooms -eq $D.floor4Rooms -and $_.loading -eq 1 }) | Select-Object -Last 1
        $settledB = @($fpB | Where-Object { $_.rooms -eq $D.floor4Rooms -and $_.loading -eq 1 }) | Select-Object -Last 1
        $settled = $settledA
        if ($null -eq $settled) { $settled = $settledB }
        if ($null -ne $settled) {
            $evidence.floor4Fingerprint = $settled.layout
            $evidence.floor4Scene = $settled.scene
        }
        $variants = [Collections.Generic.List[object]]::new()
        foreach ($candidate in @($fpA + $fpB)) {
            if ($candidate.rooms -eq $D.floor4Rooms -and $candidate.loading -eq 1) { continue }
            $variants.Add([ordered]@{
                role = $candidate.role; end = $candidate.end; floor = $candidate.floor
                scene = $candidate.scene; seed = $candidate.seed; index = $candidate.index
                loading = $candidate.loading; rooms = $candidate.rooms; layout = $candidate.layout
                ignoredReason = 'not-settled-floor4-line (residual layer row)'
            })
        }
        $evidence.floor4FingerprintVariants = @($variants)

        # ---------------------------------------------------------------- floor4 route
        $routeA = @(Get-FiveFloorOrderedRoute -Items @($rooms | Where-Object { $_.role -eq 'A' -and $_.floor -eq $D.floor4 }))
        $routeB = @(Get-FiveFloorOrderedRoute -Items @($rooms | Where-Object { $_.role -eq 'B' -and $_.floor -eq $D.floor4 }))
        $evidence.floor4RouteNames.A = @($routeA | ForEach-Object { $_.name })
        $evidence.floor4RouteNames.B = @($routeB | ForEach-Object { $_.name })
        $routeRecords = [Collections.Generic.List[object]]::new()
        foreach ($entry in @($routeA + $routeB)) {
            $routeRecords.Add([ordered]@{
                role = $entry.role; step = $entry.step; name = $entry.name
                category = $entry.category; seconds = $entry.seconds
            })
        }
        $evidence.floor4Route = @($routeRecords)
        $adjacencyA = Test-FiveFloorRouteAdjacency -OrderedRoute $routeA
        $adjacencyB = Test-FiveFloorRouteAdjacency -OrderedRoute $routeB
        $evidence.routeAdjacent.A = $adjacencyA
        $evidence.routeAdjacent.B = $adjacencyB
        $adjacency = $adjacencyA -or $adjacencyB
        $routeExists = ($routeA.Count -gt 0 -or $routeB.Count -gt 0)
        $routeTargetMissing = $false
        if ($routeExists) {
            $hasTarget = (@($routeA | Where-Object { $_.name -ceq $D.routeTo }).Count -gt 0) -or
                (@($routeB | Where-Object { $_.name -ceq $D.routeTo }).Count -gt 0)
            $routeTargetMissing = -not $hasTarget
        }

        # ---------------------------------------------------------------- egress and departures
        $egressFloor4 = @($egress | Where-Object { $_.floor -eq $D.floor4 -and $_.verdict -eq 'PASS' -and $_.to -ceq $D.egress })
        if ($egressFloor4.Count -gt 0) {
            $evidence.egress = $D.egress
            $evidence.egressSource = 'FULLRUN boss-egress PASS floor=4'
        } elseif ($routeExists) {
            $exitStep = @($routeA + $routeB | Where-Object { $_.name -ceq $D.egress }) | Select-Object -First 1
            if ($null -ne $exitStep) {
                $evidence.egress = $D.egress
                $evidence.egressSource = 'COMBAT-ROOM step named Exit_Room_Basic'
            }
        }
        $evidence.floor4Depart.A = (@($departs | Where-Object { $_.role -eq 'A' -and $_.floor -eq $D.floor4 }).Count -gt 0)
        $evidence.floor4Depart.B = (@($departs | Where-Object { $_.role -eq 'B' -and $_.floor -eq $D.floor4 }).Count -gt 0)

        $passLine = @($passLines | Select-Object -Last 1)
        if ($passLine.Count -gt 0) { $evidence.progressionPassLine = $passLine[0].text }
        $failLine = @($failLines | Select-Object -Last 1)
        if ($failLine.Count -gt 0) { $evidence.progressionFailLine = $failLine[0].text }
        $maxFloor = 0
        foreach ($progress in $progressFloors) { if ($progress.floor -gt $maxFloor) { $maxFloor = $progress.floor } }
        $evidence.floorsReached = $maxFloor

        # ---------------------------------------------------------------- result.json + TSV
        $result = $null
        if ($nativePresent) {
            $resultPath = Join-Path $native 'result.json'
            if (Test-Path -LiteralPath $resultPath -PathType Leaf) {
                try { $result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json }
                catch { $missing.Add('result.json:bad-json') }
            } else {
                $missing.Add('result.json:missing')
            }
        }
        if ($null -ne $result) {
            $evidence.resultStatus = [string]$result.status
            $evidence.resultFloorProgression = ($result.floorProgression -eq $true)
            if ($null -ne $result.progressionFloors) { $evidence.resultProgressionFloors = [int]$result.progressionFloors }
            if ($null -ne $result.seed) { $evidence.runSeed = [long]$result.seed }
        }
        if ($null -eq $evidence.runSeed -and $outDir -ne '') {
            $casePath = Join-Path $outDir 'case-result.json'
            if (Test-Path -LiteralPath $casePath -PathType Leaf) {
                try {
                    $case = Get-Content -LiteralPath $casePath -Raw | ConvertFrom-Json
                    if ($null -ne $case.runSeed) { $evidence.runSeed = [long]$case.runSeed }
                } catch { $missing.Add('case-result.json:bad-json') }
            }
        }
        $tsvA = Get-FiveFloorTsvSummary -Path (Join-Path $native 'A/floor-progression.tsv')
        $tsvB = Get-FiveFloorTsvSummary -Path (Join-Path $native 'B/floor-progression.tsv')
        $evidence.tsv = [ordered]@{ A = $tsvA; B = $tsvB }

        # ---------------------------------------------------------------- exception text
        $exceptionText = ''
        $exceptionSource = ''
        $runnerCandidates = [Collections.Generic.List[string]]::new()
        if (-not [string]::IsNullOrWhiteSpace($RunnerLogPath)) {
            try { $runnerCandidates.Add([IO.Path]::GetFullPath($RunnerLogPath)) } catch { }
        }
        if ($native -ne '') {
            $runnerCandidates.Add((Join-Path $native 'runner.log'))
            $runnerCandidates.Add((Join-Path $native 'runner.log.txt'))
            $parent = Split-Path -Parent $native
            if (-not [string]::IsNullOrWhiteSpace($parent)) {
                $runnerCandidates.Add((Join-Path $parent 'runner.log'))
                $runnerCandidates.Add((Join-Path $parent 'runner.log.txt'))
            }
        }
        foreach ($path in $runnerCandidates) {
            if ($exceptionText -ne '') { break }
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
            try {
                $tail = @(Get-Content -LiteralPath $path -Tail 400 -ErrorAction SilentlyContinue)
                for ($i = $tail.Count - 1; $i -ge 0; $i--) {
                    $match = [regex]::Match([string]$tail[$i], 'Combat native room walk (?<room>\S+)')
                    if ($match.Success) { $exceptionText = ([string]$tail[$i]).Trim(); $exceptionSource = $path; break }
                }
            } catch { }
        }
        foreach ($role in @('A','B')) {
            if ($exceptionText -ne '') { break }
            if (-not $nativePresent) { break }
            $donePath = Join-Path $native ($role + '/done.txt')
            if (-not (Test-Path -LiteralPath $donePath -PathType Leaf)) { continue }
            try {
                $done = @(Get-Content -LiteralPath $donePath -Tail 20 -ErrorAction SilentlyContinue)
                for ($i = $done.Count - 1; $i -ge 0; $i--) {
                    $match = [regex]::Match([string]$done[$i], 'Combat native room walk (?<room>\S+)')
                    if ($match.Success) { $exceptionText = ([string]$done[$i]).Trim(); $exceptionSource = $donePath; break }
                }
            } catch { }
        }
        if ($exceptionText -eq '') { $missing.Add('exception-text:missing') }

        # ---------------------------------------------------------------- failure signature
        $receiptA = $null
        if ($nativePresent) {
            $receiptPath = Join-Path $native 'A/floor-progression.json'
            if (Test-Path -LiteralPath $receiptPath -PathType Leaf) {
                try { $receiptA = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json }
                catch { $missing.Add('floor-progression-A:bad-json') }
            } else {
                $missing.Add('floor-progression-A:missing')
            }
        }
        $receiptFresh = $false
        if ($null -ne $receiptA) {
            $receiptFresh = ([string]$receiptA.status -eq 'FAIL' -and [int]$receiptA.failedFloor -gt 0 -and
                -not [string]::IsNullOrWhiteSpace([string]$receiptA.failureKind))
        }
        $walk = @($walkFailed | Where-Object { $_.role -eq 'A' }) | Select-Object -Last 1
        if ($null -eq $walk) { $walk = @($walkFailed) | Select-Object -Last 1 }
        $signature = [ordered]@{
            present = ($null -ne $walk)
            complete = $false
            kind = ''
            phase = ''
            floor = 0
            reason = ''
            sourceRoom = ''
            targetRoom = ''
            nextRoom = ''
            goal = ''
            nearest = ''
            door = ''
            sealed = $false
            roomSource = ''
            exceptionText = $exceptionText
            exceptionSource = $exceptionSource
            elapsedMsLeg = 0
            elapsedLineSeconds = $null
            windowSeconds = $null
            windowMinSeconds = $D.windowMinSeconds
            windowMaxSeconds = $D.windowMaxSeconds
            windowOk = $false
            deadlineSeconds = 0
            stop = ''
            nextPoint = ''
            stopMismatch = $false
            walkLine = ''
            role = ''
            receiptFresh = $receiptFresh
        }
        if ($null -ne $walk) {
            $pairs = ConvertFrom-FiveFloorKeyValues -Line $walk.detail
            $signature.walkLine = $walk.text
            $signature.role = $walk.role
            $signature.floor = $walk.floor
            $signature.reason = [string]$pairs['reason']
            $signature.sourceRoom = [string]$pairs['room']
            $signature.targetRoom = [string]$pairs['target']
            $signature.nextRoom = [string]$pairs['next']
            $signature.goal = [string]$pairs['goal']
            $signature.nearest = [string]$pairs['nearest']
            $signature.door = [string]$pairs['door']
            $sealedValue = $false
            $signature.sealed = [bool]::TryParse([string]$pairs['sealed'], [ref]$sealedValue) -and $sealedValue
            if (-not [string]::IsNullOrWhiteSpace($signature.sourceRoom)) { $signature.roomSource = 'log' }
            $walkKind = ''
            if ($signature.reason -eq 'room-deadline') { $walkKind = 'walk-room-deadline' }
            if ($receiptFresh) {
                $signature.kind = [string]$receiptA.failureKind
                $signature.phase = [string]$receiptA.failurePhase
                $signature.elapsedMsLeg = [int]$receiptA.failureElapsedMs
                $signature.deadlineSeconds = [int]$receiptA.failureDeadlineSeconds
            }
            if ([string]::IsNullOrWhiteSpace($signature.kind)) { $signature.kind = $walkKind }
            if ([string]::IsNullOrWhiteSpace($signature.phase) -and $adjacency -and $walk.floor -eq $D.floor4) {
                $signature.phase = $D.failurePhase
            }
            if ($signature.deadlineSeconds -le 0 -and $signature.kind -eq $D.failureKind) {
                $signature.deadlineSeconds = $D.deadlineSeconds
            }
            $connectorStep = @($rooms | Where-Object { $_.role -eq $walk.role -and $_.floor -eq $D.floor4 -and $_.name -ceq $D.routeTo }) | Select-Object -Last 1
            if ($null -ne $connectorStep -and $null -ne $connectorStep.seconds -and $null -ne $walk.seconds) {
                $signature.windowSeconds = [Math]::Round(($walk.seconds - $connectorStep.seconds), 3)
            }
            $signature.elapsedLineSeconds = $walk.seconds
            $signature.windowOk = ($null -ne $signature.windowSeconds -and
                $signature.windowSeconds -ge $D.windowMinSeconds -and $signature.windowSeconds -le $D.windowMaxSeconds)
            $lastStall = @($stalls | Where-Object { $_.role -eq $walk.role }) | Select-Object -Last 1
            if ($null -ne $lastStall) {
                $stallPairs = ConvertFrom-FiveFloorKeyValues -Line $lastStall.detail
                if (-not [string]::IsNullOrWhiteSpace([string]$stallPairs['stop'])) { $signature.stop = [string]$stallPairs['stop'] }
                elseif (-not [string]::IsNullOrWhiteSpace([string]$stallPairs['to'])) { $signature.stop = [string]$stallPairs['to'] }
                if (-not [string]::IsNullOrWhiteSpace([string]$stallPairs['next'])) { $signature.nextPoint = [string]$stallPairs['next'] }
            }
            if ([string]::IsNullOrWhiteSpace($signature.nextPoint) -and -not [string]::IsNullOrWhiteSpace([string]$pairs['next']) -and [string]$pairs['next'] -ne 'none') {
                $signature.nextPoint = [string]$pairs['next']
            }
            if (-not [string]::IsNullOrWhiteSpace($signature.stop)) {
                $signature.stopMismatch = ($signature.stop -ne $D.stop)
            }
            $targetOk = ($signature.targetRoom -ceq $D.routeTo)
            $sourceOk = ($signature.sourceRoom -ceq $D.routeFrom)
            $exceptionOk = ($exceptionText.Contains($D.routeTo))
            $signature.complete = ($walk.floor -eq $D.floor4 -and
                $signature.reason -eq 'room-deadline' -and
                $signature.kind -eq $D.failureKind -and
                $signature.phase -eq $D.failurePhase -and
                $targetOk -and $sourceOk -and $exceptionOk -and
                ([int]$signature.deadlineSeconds -eq $D.deadlineSeconds) -and
                $signature.windowOk -and
                $adjacency)
            if (-not $signature.complete) {
                if ($signature.targetRoom -ceq $D.routeFrom -and $signature.sourceRoom -ceq $D.routeTo) {
                    $missing.Add('failure-signature:reversed-walk-room-target')
                } elseif (-not $targetOk) { $missing.Add('failure-signature:target-not-expected-room') }
                elseif (-not $sourceOk) { $missing.Add('failure-signature:source-room-empty-or-other') }
                elseif (-not $exceptionOk) { $missing.Add('failure-signature:exception-text-missing-target') }
                elseif (-not $signature.windowOk) { $missing.Add('failure-signature:elapsed-window-out-of-range') }
            }
        }
        $evidence.failureSignature = [pscustomobject]$signature

        $failureClaimed = ($failLines.Count -gt 0) -or ($ChildExit -ne 0) -or
            ($evidence.resultStatus -ne '' -and $evidence.resultStatus -ne 'PASS') -or $receiptFresh
        $evidence.failureClaimed = $failureClaimed

        # ---------------------------------------------------------------- target-leg warps
        $targetLegWarps = [Collections.Generic.List[object]]::new()
        foreach ($role in @('A','B')) {
            $ordered = @($roleLines[$role])
            if ($ordered.Count -eq 0) { continue }
            $start = -1
            $end = $ordered.Count
            for ($i = 0; $i -lt $ordered.Count; $i++) {
                $text = $ordered[$i].text
                if ($start -lt 0 -and $text -match ('COMBAT-ROOM floor=' + $D.floor4 + ' step=\d+ name=' + [regex]::Escape($D.routeFrom) + ' ')) { $start = $i; continue }
                if ($start -ge 0 -and $text -match ('COMBAT-ROOM floor=' + $D.floor4 + ' step=\d+ name=' + [regex]::Escape($D.routeTo) + ' ')) { continue }
                if ($start -ge 0 -and $text -match ('COMBAT-ROOM floor=' + $D.floor4 + ' step=\d+ ') -and
                    $text -notmatch ('name=' + [regex]::Escape($D.routeTo) + ' ')) {
                    $end = $i; break
                }
            }
            if ($start -ge 0) {
                foreach ($warp in $warps) {
                    if ($warp.role -ne $role) { continue }
                    $warpIndex = -1
                    for ($i = 0; $i -lt $ordered.Count; $i++) {
                        if ($ordered[$i].text -ceq $warp.text) { $warpIndex = $i; break }
                    }
                    if ($warpIndex -lt 0) { continue }
                    if ($warpIndex -ge $start -and $warpIndex -lt $end) {
                        $targetLegWarps.Add([ordered]@{
                            role = $warp.role; floor = $warp.floor; room = $warp.room; from = $warp.from
                            to = $warp.to; goal = $warp.goal; reason = $warp.reason
                            stuckSeconds = $warp.stuckSeconds; warps = $warp.warps
                            lineSeconds = $warp.lineSeconds
                        })
                    }
                }
            }
        }
        $evidence.warpEvents = @($targetLegWarps)
        $evidence.warpCount = $targetLegWarps.Count
        $warpsAll = [Collections.Generic.List[object]]::new()
        foreach ($warp in $warps) {
            $warpsAll.Add([ordered]@{
                role = $warp.role; floor = $warp.floor; room = $warp.room; from = $warp.from
                to = $warp.to; goal = $warp.goal; reason = $warp.reason
                stuckSeconds = $warp.stuckSeconds; warps = $warp.warps
                lineSeconds = $warp.lineSeconds; targetLeg = $warp.targetLeg
            })
        }
        $evidence.warpEventsAll = @($warpsAll)
        $evidence.routeNoskip = @($noskip | ForEach-Object { $_.text })
        $evidence.routeExhausted = @($exhausted | ForEach-Object { $_.text })
        $evidence.routeReroute = @($reroute | ForEach-Object { $_.text })

        # ---------------------------------------------------------------- repro precondition (R2)
        $settledALayout = ''
        $settledBLayout = ''
        if ($null -ne $settledA) { $settledALayout = $settledA.layout }
        if ($null -ne $settledB) { $settledBLayout = $settledB.layout }
        $fingerprintsAgree = ($settledALayout -ne '' -and $settledBLayout -ne '' -and $settledALayout -ceq $settledBLayout)
        $declared = [ordered]@{
            runSeed = $D.runSeed; floor4 = $D.floor4; floor4Seed = $D.floor4Seed
            floor4Rooms = $D.floor4Rooms; floor4Fingerprint = $D.floor4Fingerprint
            routeFrom = $D.routeFrom; routeTo = $D.routeTo; egress = $D.egress
            deadlineSeconds = $D.deadlineSeconds
            window = [ordered]@{ minSeconds = $D.windowMinSeconds; maxSeconds = $D.windowMaxSeconds }
        }
        $observed = [ordered]@{
            runSeed = $evidence.runSeed
            floor4Seed = $evidence.floor4Seed
            floor4Rooms = $evidence.floor4Rooms
            fingerprintA = $settledALayout
            fingerprintB = $settledBLayout
            fingerprintsAgree = $fingerprintsAgree
            fingerprintVariants = @($variants).Count
            shaA = $evidence.floor4Sha.A
            shaB = $evidence.floor4Sha.B
            routeA = $evidence.floor4RouteNames.A
            routeB = $evidence.floor4RouteNames.B
            routeAdjacentA = $adjacencyA
            routeAdjacentB = $adjacencyB
            egress = $evidence.egress
            egressSource = $evidence.egressSource
            floorsReached = $maxFloor
        }
        $reasons = [Collections.Generic.List[object]]::new()
        $mismatches = [Collections.Generic.List[string]]::new()
        if ($null -eq $evidence.runSeed) { $reasons.Add([ordered]@{ code = 'run-seed-missing'; category = 'missing' }) }
        elseif ([long]$evidence.runSeed -ne [long]$D.runSeed) { $reasons.Add([ordered]@{ code = 'run-seed-mismatch'; category = 'mismatch' }); $mismatches.Add('run-seed-mismatch') }
        if ($null -eq $layoutA -and $null -eq $layoutB) {
            $reasons.Add([ordered]@{ code = 'floor4-layout-missing'; category = 'missing' })
        } else {
            if ($null -ne $evidence.floor4Seed -and [long]$evidence.floor4Seed -ne [long]$D.floor4Seed) {
                $reasons.Add([ordered]@{ code = 'floor4-seed-mismatch'; category = 'mismatch' }); $mismatches.Add('floor4-seed-mismatch')
            }
            if ($null -ne $evidence.floor4Rooms -and [int]$evidence.floor4Rooms -ne [int]$D.floor4Rooms) {
                $reasons.Add([ordered]@{ code = 'floor4-rooms-mismatch'; category = 'mismatch' }); $mismatches.Add('floor4-rooms-mismatch')
            }
        }
        foreach ($roleEntry in @(@{ role = 'A'; layout = $settledALayout }, @{ role = 'B'; layout = $settledBLayout })) {
            if ([string]::IsNullOrEmpty($roleEntry.layout)) {
                $reasons.Add([ordered]@{ code = ('fingerprint-' + $roleEntry.role + '-settled-missing'); category = 'missing' })
            } elseif ($roleEntry.layout -cne $D.floor4Fingerprint) {
                $reasons.Add([ordered]@{ code = ('fingerprint-' + $roleEntry.role + '-mismatch'); category = 'mismatch' }); $mismatches.Add('fingerprint-mismatch')
            }
        }
        if ($settledALayout -ne '' -and $settledBLayout -ne '' -and -not $fingerprintsAgree) {
            $reasons.Add([ordered]@{ code = 'fingerprint-a-b-disagree'; category = 'mismatch' }); $mismatches.Add('fingerprint-a-b-disagree')
        }
        if (-not $routeExists) {
            $reasons.Add([ordered]@{ code = 'route-missing'; category = 'missing' })
        } else {
            if ($routeTargetMissing) { $reasons.Add([ordered]@{ code = 'route-target-room-missing'; category = 'bypass' }) }
            elseif (-not $adjacency) { $reasons.Add([ordered]@{ code = 'route-order-wrong'; category = 'mismatch' }); $mismatches.Add('route-order-wrong') }
        }
        if ($evidence.egress -eq '') {
            $reasons.Add([ordered]@{ code = 'egress-missing'; category = 'missing' })
        } elseif ($evidence.egress -cne $D.egress) {
            $reasons.Add([ordered]@{ code = 'egress-mismatch'; category = 'mismatch' }); $mismatches.Add('egress-mismatch')
        }
        $missingCore = @($reasons | Where-Object { $_.category -eq 'missing' -and $_.code -in @(
            'run-seed-missing','floor4-layout-missing','fingerprint-A-settled-missing','fingerprint-B-settled-missing','route-missing') })
        $precondition = [ordered]@{
            declared = $declared
            observed = $observed
            passed = ($mismatches.Count -eq 0 -and $missingCore.Count -eq 0)
            reasons = @($reasons)
            missingKeys = @($reasons | Where-Object { $_.category -eq 'missing' } | ForEach-Object { $_.code })
            mismatchKeys = @($mismatches)
        }
        $evidence.reproPrecondition = [pscustomobject]$precondition

        # ---------------------------------------------------------------- acceptance evidence (R3.1)
        $passLineOk = ($passLines.Count -gt 0 -and $passLine[0].floors -eq $D.floors -and $passLine[0].departures -eq $D.departures)
        $tsvOk = ($tsvA.present -and $tsvB.present -and
            $tsvA.rows -eq $D.floors -and $tsvB.rows -eq $D.floors -and
            $tsvA.passedRows -eq $D.floors -and $tsvB.passedRows -eq $D.floors -and
            $tsvA.floor4Passed -and $tsvB.floor4Passed -and
            $tsvA.floor4Fingerprint -ceq $D.floor4Fingerprint -and $tsvB.floor4Fingerprint -ceq $D.floor4Fingerprint)
        $acceptance = ($null -ne $result -and
            [string]$result.status -eq 'PASS' -and
            [int]$result.launched -eq 2 -and
            $result.floorProgression -eq $true -and
            [int]$result.progressionFloors -eq $D.floors -and
            $adjacency -and $fingerprintsAgree -and
            $settledALayout -ceq $D.floor4Fingerprint -and $settledBLayout -ceq $D.floor4Fingerprint -and
            $evidence.egress -ceq $D.egress -and
            $evidence.floor4Depart.A -and $evidence.floor4Depart.B -and
            $passLineOk -and $tsvOk -and
            $targetLegWarps.Count -eq 0 -and $noskip.Count -eq 0 -and $exhausted.Count -eq 0)
        $evidence.acceptanceComplete = $acceptance

        # ---------------------------------------------------------------- environment markers
        $runnerText = ''
        foreach ($path in $runnerCandidates) {
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
            try { $runnerText += ([IO.File]::ReadAllText($path)) } catch { }
        }
        foreach ($role in @('A','B')) {
            if (-not $nativePresent) { break }
            $donePath = Join-Path $native ($role + '/done.txt')
            if (Test-Path -LiteralPath $donePath -PathType Leaf) {
                try { $runnerText += ([IO.File]::ReadAllText($donePath)) } catch { }
            }
        }
        $envMarkers = $false
        if ($runnerText -match 'TIMEDOUT|UNRESPONSIVE|FRAME_HEARTBEAT_STALLED|child killed|EARLY_EXIT_OR_INCOMPLETE') { $envMarkers = $true }
        if ($null -ne $result) {
            $resultFailure = [string]$result.failure
            if ([string]$result.status -match 'RUNNER_TIMEOUT' -or $resultFailure -match 'TIMEDOUT|UNRESPONSIVE|FRAME_HEARTBEAT_STALLED') { $envMarkers = $true }
        }
        $evidence.envMarker = $envMarkers

        # ---------------------------------------------------------------- verdict
        $evidenceBearing = (@($roleLines['A']).Count + @($roleLines['B']).Count) -gt 0 -or ($null -ne $result)
        $bypass = ($targetLegWarps.Count -gt 0) -or ($noskip.Count -gt 0) -or ($exhausted.Count -gt 0) -or
            ($routeExists -and $routeTargetMissing)
        if (-not $evidenceBearing) {
            $evidence.verdict = 'INVALID'
            $evidence.verdictDetail = @('no-role-logs-and-no-result-json')
        } elseif ($mismatches.Count -gt 0) {
            $evidence.verdict = 'UNCOVERED'
            $evidence.verdictDetail = @('repro-precondition-mismatch') + @($mismatches)
        } elseif ($bypass) {
            $evidence.verdict = 'BYPASSED'
            $detail = [Collections.Generic.List[string]]::new()
            if ($targetLegWarps.Count -gt 0) { $detail.Add('target-leg-warp=' + $targetLegWarps.Count) }
            if ($noskip.Count -gt 0) { $detail.Add('route-noskip=' + $noskip.Count) }
            if ($exhausted.Count -gt 0) { $detail.Add('route-exhausted=' + $exhausted.Count) }
            if ($routeExists -and $routeTargetMissing) { $detail.Add('route-target-room-missing') }
            $evidence.verdictDetail = @($detail)
        } elseif ($signature.complete) {
            $evidence.verdict = 'FAIL_SIGNATURE'
            $evidence.verdictDetail = @('walk-room-deadline floor=4 source=' + $D.routeFrom + ' target=' + $D.routeTo + ' window=' + [string]$signature.windowSeconds)
        } elseif ($acceptance) {
            $evidence.verdict = 'PASS_ACCEPTANCE'
            $evidence.verdictDetail = @('five-floor PASS with floor4 route/egress/departure evidence')
        } elseif ($envMarkers) {
            $evidence.verdict = 'ENV'
            $evidence.verdictDetail = @('runner-timeout-or-heartbeat-stop')
        } elseif ($failureClaimed) {
            $evidence.verdict = 'INVALID'
            $evidence.verdictDetail = @('failure-claimed-without-complete-signature')
        } else {
            $evidence.verdict = 'UNCOVERED'
            $evidence.verdictDetail = @('floor4-or-connector-ledger-not-observed')
        }
        $evidence.missingSources = @($missing)
        # The run's single verdict is carried on the signature object as well (R5: failureSignature
        # travels with the receipt; the top-level fields stay scannable on their own).
        if ($null -ne $evidence.failureSignature) {
            $evidence.failureSignature | Add-Member -NotePropertyName verdict -NotePropertyValue $evidence.verdict -Force
            $evidence.failureSignature | Add-Member -NotePropertyName verdictDetail -NotePropertyValue @($evidence.verdictDetail) -Force
        }
    } catch {
        $evidence.verdict = 'INVALID'
        $evidence.verdictDetail = @('helper-error:' + $_.Exception.Message)
        $evidence.missingSources = @($evidence.missingSources) + @('helper:error')
    }
    return [pscustomobject]$evidence
}
