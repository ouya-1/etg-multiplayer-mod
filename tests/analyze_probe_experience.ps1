param([Parameter(Mandatory=$true)][string]$Run, [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$root = (Resolve-Path -LiteralPath $Run).Path
$result = Get-Content -LiteralPath (Join-Path $root 'result.json') -Raw | ConvertFrom-Json
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $root ('experience-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Existing experience evidence is preserved.' }
$out = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$invariant = [Globalization.CultureInfo]::InvariantCulture
$inventory = [Collections.Generic.List[object]]::new()
function Track([string]$Path) {
    if (Test-Path -LiteralPath $Path) {
        $inventory.Add([pscustomobject]@{path=[IO.Path]::GetRelativePath($root, $Path)
            sha256=(Get-FileHash -LiteralPath $Path).Hash; bytes=(Get-Item -LiteralPath $Path).Length})
    }
}
function Number([string]$Text) { [double]::Parse($Text, $invariant) }
# #238: a per-frame gen1/gen2/heap column that is absent or unparsable stays $null (unknown),
# never a fabricated zero - the same rule the existing GC0 column already follows.
function Counter($Row, [string]$Name, [ref]$Invalid) {
    if (-not $Row.PSObject.Properties[$Name] -or [string]::IsNullOrWhiteSpace($Row.$Name)) { return $null }
    $parsed = 0L
    if ([long]::TryParse($Row.$Name, [ref]$parsed) -and $parsed -ge 0) { return $parsed }
    $Invalid.Value++
    return $null
}
function Distribution($Values) {
    $v = @($Values | Sort-Object)
    if (-not $v.Count) { return $null }
    $sum = ($v | Measure-Object -Sum).Sum
    [ordered]@{count=$v.Count; mean=$sum/$v.Count
        p50=$v[[Math]::Max(0,[Math]::Ceiling($v.Count*0.50)-1)]
        p95=$v[[Math]::Max(0,[Math]::Ceiling($v.Count*0.95)-1)]
        p99=$v[[Math]::Max(0,[Math]::Ceiling($v.Count*0.99)-1)]; max=$v[-1]; sum=$sum}
}
# #86: frame summaries are dictionaries; reading a missing key as a property used to abort the
# whole analysis (EXPERIENCE_ANALYSIS_FAILED: over50Ms). Missing fields stay explicit strings, never
# a fabricated zero and never an exception.
$script:MissingFrameFields = [Collections.Generic.List[string]]::new()
function FrameField($Frame, [string]$Name) {
    if ($null -eq $Frame) { return $null }
    if ($Frame -is [Collections.IDictionary]) {
        if ($Frame.Contains($Name)) { return $Frame[$Name] }
    } elseif ($null -ne $Frame.PSObject.Properties[$Name]) {
        return $Frame.$Name
    }
    if (-not $script:MissingFrameFields.Contains($Name)) { $script:MissingFrameFields.Add($Name) }
    return ('<missing:' + $Name + '>')
}
function FrameText($Frame, [string]$Name, [string]$Format) {
    $value = FrameField $Frame $Name
    if ($value -is [string] -and $value.StartsWith('<missing:', [StringComparison]::Ordinal)) { return $value }
    if ($null -eq $value) { return 'null' }
    if ($Format -eq 'int') { return [string]$value }
    return [string]::Format($invariant, $Format, [double]$value)
}
function FrameSummary($Frames) {
    $f = @($Frames)
    $d = Distribution @($f | ForEach-Object deltaMs)
    if (-not $d) { return $null }
    $streak = 0; $longest = 0; $stallMs = 0.0; $previous = -1
    foreach ($row in $f) {
        if ($row.frame -ne $previous + 1) { $streak = 0 }
        if ($row.deltaMs -gt 50) { $streak++; $stallMs += $row.deltaMs }
        else { $streak = 0 }
        $longest = [Math]::Max($longest, $streak)
        $previous = $row.frame
    }
    $d['fpsFromMeanInterval'] = 1000/$d.mean
    $d['over33_333Ms'] = @($f | Where-Object deltaMs -gt (1000.0/30)).Count
    $d['over50Ms'] = @($f | Where-Object deltaMs -gt 50).Count
    $d['over100Ms'] = @($f | Where-Object deltaMs -gt 100).Count
    $d['over250Ms'] = @($f | Where-Object deltaMs -gt 250).Count
    $d['over50MsDuration'] = $stallMs
    $d['longestOver50ConsecutiveSamples'] = $longest
    return $d
}
function Peak($Rows, [string]$Property) {
    # Attribute rows are heterogeneous by design (a diag line only carries send= when the send counters
    # matched), so `$_.$Property` must be read defensively. Under Set-StrictMode -Version 2.0 - which
    # ProbeBossRoutePlan.ps1 leaves in the session it is dot-sourced into - a missing property throws
    # PropertyNotFoundException inside the Where-Object script block, and that surfaced as
    # EXPERIENCE_ANALYSIS_FAILED (gull g9, bulletking b5/b6/b12). Reading the row as a dictionary keeps
    # the peak semantics identical for present properties and returns $null when none carries it.
    $values = @($Rows | Where-Object { $_ -ne $null } | ForEach-Object {
        $bag = $_
        if ($bag -is [System.Collections.IDictionary]) { $bag[$Property] }
        elseif ($bag.PSObject.Properties[$Property]) { $bag.$Property }
        else { $null }
    } | Where-Object { $null -ne $_ })
    if ($values.Count) { return ($values | Measure-Object -Maximum).Maximum }
    return $null
}
function FrameGcSummary($Frames) {
    $f = @($Frames)
    $known = @($f | Where-Object { $null -ne $_.gc0Delta })
    $with = @($known | Where-Object gc0Delta -gt 0)
    $without = @($known | Where-Object gc0Delta -eq 0)
    [ordered]@{knownIntervals=$known.Count; unknownIntervals=$f.Count-$known.Count
        observedCollections=$(if ($known.Count) { ($known | Measure-Object gc0Delta -Sum).Sum } else { $null })
        withCollection=(FrameSummary $with); withoutCollection=(FrameSummary $without)}
}
function Spikes($Frames, $Events) {
    foreach ($row in @($Frames | Sort-Object deltaMs -Descending | Select-Object -First 10)) {
        $before = @($Events | Where-Object seconds -le $row.seconds | Select-Object -Last 2)
        [pscustomobject]@{frame=$row.frame; seconds=$row.seconds; deltaMs=$row.deltaMs
            loading=$row.loading; gc0Delta=$row.gc0Delta; gc1Delta=$row.gc1Delta
            gc2Delta=$row.gc2Delta; heapDelta=$row.heapDelta; precedingTrace=$before}
    }
}
Track (Join-Path $root 'result.json')
Track $PSCommandPath
$ends = @()
$frameTimingRoles = [Collections.Generic.List[object]]::new()
foreach ($role in @($result.roles)) {
    $runtimeName = if ($result.roleRuntimes -and $result.roleRuntimes.$role) { $result.roleRuntimes.$role } else { $role }
    if ($runtimeName -cnotmatch '^[A-D](?:-restarted)?$') { throw 'Invalid role runtime directory.' }
    $dir = Join-Path $root $runtimeName
    $gaps = [Collections.Generic.List[string]]::new()
    $tracePath = Join-Path $dir 'realplay.log'
    $events = @(); $floorReady = $null
    if (Test-Path -LiteralPath $tracePath) {
        Track $tracePath
        $events = @(foreach ($line in [IO.File]::ReadLines($tracePath)) {
            if ($line -match '^([\d.]+) (.+)$') {
                [pscustomobject]@{seconds=(Number $Matches[1]); text=$Matches[2]}
            }
        })
        $ready = @($events | Where-Object text -match '^READY native floor \d+$')
        if ($ready.Count) { $floorReady = $ready[0].seconds }
    } else { $gaps.Add('realplay.log missing') }
    $frames = @(); $invalidFrames = 0; $frameGaps = 0; $lastFrame = -1; $lastSeconds = -1.0
    $lastGc0 = $null; $invalidGcRows = 0
    $lastGc1 = $null; $lastGc2 = $null; $lastHeap = $null; $auxInvalid = 0
    $framePath = Join-Path $dir 'frame-times.tsv'
    if (Test-Path -LiteralPath $framePath) {
        Track $framePath
        $frames = @(foreach ($row in Import-Csv -LiteralPath $framePath -Delimiter "`t") {
            try {
                $seconds = Number $row.seconds; $ms = Number $row.deltaMs; $frame = [int]$row.frame
                if (-not [double]::IsFinite($ms) -or $ms -le 0 -or
                    -not [double]::IsFinite($seconds) -or $row.loading -notin @('True','False') -or
                    $frame -le $lastFrame -or $seconds -lt $lastSeconds) { throw 'Invalid frame row' }
                if ($lastFrame -ge 0 -and $frame -gt $lastFrame + 1) { $frameGaps += $frame - $lastFrame - 1 }
                $gc0 = $null; $gc0Delta = $null; $counter = 0L
                if ($row.PSObject.Properties['gc0'] -and -not [string]::IsNullOrWhiteSpace($row.gc0)) {
                    if ([long]::TryParse($row.gc0, [ref]$counter) -and $counter -ge 0) {
                        $gc0 = $counter
                        if ($null -ne $lastGc0 -and $frame -eq $lastFrame + 1) {
                            if ($gc0 -ge $lastGc0) { $gc0Delta = $gc0 - $lastGc0 }
                            else { $invalidGcRows++ }
                        }
                    } else { $invalidGcRows++ }
                }
                $lastGc0 = $gc0
                # #238: gen1/gen2 and the managed heap total follow the identical adjacent-row rule,
                # so a frame gap, a missing column or a regressed counter leaves the interval unknown.
                $gc1 = Counter $row 'gc1' ([ref]$auxInvalid)
                $gc2 = Counter $row 'gc2' ([ref]$auxInvalid)
                $heap = Counter $row 'heapBytes' ([ref]$auxInvalid)
                $gc1Delta = $null; $gc2Delta = $null; $heapDelta = $null
                if ($frame -eq $lastFrame + 1) {
                    if ($null -ne $lastGc1 -and $null -ne $gc1 -and $gc1 -ge $lastGc1) { $gc1Delta = $gc1 - $lastGc1 }
                    if ($null -ne $lastGc2 -and $null -ne $gc2 -and $gc2 -ge $lastGc2) { $gc2Delta = $gc2 - $lastGc2 }
                    if ($null -ne $lastHeap -and $null -ne $heap) { $heapDelta = $heap - $lastHeap }
                }
                $lastGc1 = $gc1; $lastGc2 = $gc2; $lastHeap = $heap
                $lastFrame = $frame; $lastSeconds = $seconds
                [pscustomobject]@{seconds=$seconds; deltaMs=$ms; frame=$frame; loading=($row.loading -eq 'True')
                    gc0=$gc0; gc0Delta=$gc0Delta
                    gc1=$gc1; gc1Delta=$gc1Delta; gc2=$gc2; gc2Delta=$gc2Delta
                    heapBytes=$heap; heapDelta=$heapDelta}
            } catch { $invalidFrames++ }
        })
    } else { $gaps.Add('frame-times.tsv missing') }
    if ($invalidFrames) { $gaps.Add("Invalid frame rows: $invalidFrames") }
    if ($frameGaps) { $gaps.Add("Unobserved frame numbers: $frameGaps") }
    if ($invalidGcRows) { $gaps.Add("Invalid per-frame GC counters: $invalidGcRows") }
    if ($auxInvalid) { $gaps.Add("Invalid per-frame gen1/gen2/heap samples: $auxInvalid") }
    # B4 (#259): the frame table's state is explicit. A header-only table is a gap, and when the run
    # requested the table it is a hard analysis failure (the runner converts that to EXPERIENCE_ANALYSIS_FAILED).
    $frameRows = $frames.Count
    $frameStatusPath = Join-Path $dir 'frame-times-status.json'
    $frameStatusReceipt = $null
    if (Test-Path -LiteralPath $frameStatusPath) {
        Track $frameStatusPath
        try { $frameStatusReceipt = Get-Content -LiteralPath $frameStatusPath -Raw | ConvertFrom-Json }
        catch { $gaps.Add('Invalid frame-times-status.json') }
    }
    if ($frameRows -gt 0 -and -not (Test-Path -LiteralPath $frameStatusPath)) {
        # N7 (#259, F10): a populated frame table without its status receipt must not read as silently complete.
        $gaps.Add('frame-times-status.json missing while frame rows present')
    }
    $frameRequested = [bool]$result.frameTiming
    $frameTimingStatus = if (-not $frameRequested) { 'disabled' } elseif ($frameRows -gt 0) { 'ok' } else { 'header-only' }
    if (Test-Path -LiteralPath $framePath) {
        if ($frameRows -eq 0) { $gaps.Add('frame-times.tsv header-only (0 data rows)') }
    } elseif ($frameRequested) {
        $gaps.Add('frame-times.tsv missing while frameTiming=true')
    }
    if ($frameRequested -and $frameRows -eq 0) {
        throw 'frame-times.tsv expected (frameTiming=true) but header-only'
    }
    $frameTimingRoles.Add([pscustomobject]@{role=$role; requested=$frameRequested; rows=$frameRows; status=$frameTimingStatus; statusFile=$frameStatusReceipt})
    $heartbeatFrame = $null; $heartbeatAhead = $null
    $heartbeatPath = Join-Path $dir 'frame-heartbeat.txt'
    if (Test-Path -LiteralPath $heartbeatPath) {
        Track $heartbeatPath
        $heartbeatValue = 0
        if ([int]::TryParse([IO.File]::ReadAllText($heartbeatPath).Trim(), [ref]$heartbeatValue) -and $heartbeatValue -ge 0) {
            $heartbeatFrame = $heartbeatValue
            if ($lastFrame -ge 0) { $heartbeatAhead = [Math]::Max(0, $heartbeatFrame - $lastFrame) }
        } else { $gaps.Add('Invalid frame heartbeat; timing tail comparison unknown') }
    } else { $gaps.Add('Frame heartbeat missing; timing tail comparison unknown') }
    $stallReported = [string]$result.failure -match ('(?m)^FRAME_HEARTBEAT_STALLED ' + [regex]::Escape([string]$role) + '(?:\s|$)')
    if ($heartbeatAhead -gt 0) { $gaps.Add("Heartbeat ahead of last valid timing frame: $heartbeatAhead") }
    if ($stallReported) {
        $gaps.Add('Watchdog frame stall reported for this role; unfinished intervals have no timing or GC delta, even when heartbeat and last recorded frame match')
    }
    $timingCoverage = [ordered]@{lastRecordedFrame=$(if ($lastFrame -ge 0) {$lastFrame} else {$null})
        heartbeatFrame=$heartbeatFrame; heartbeatAheadOfRecordedFrames=$heartbeatAhead
        watchdogStallReported=$stallReported; watchdogStallDurationMs=$null}
    $floorFrames = @($frames | Where-Object { $null -ne $floorReady -and $_.seconds -ge $floorReady -and -not $_.loading })
    $spikes = @(Spikes $frames $events)
    $floorSpikes = @(Spikes $floorFrames $events)
    # A sampled phase is not a per-frame trace. Only use intervals fully bracketed
    # by adjacent fight samples in the same room, without bridging malformed rows.
    $combatWindows = [Collections.Generic.List[object]]::new()
    $combatFrames = [Collections.Generic.List[object]]::new()
    $combatPath = Join-Path $dir 'combat.tsv'
    $combatRows = 0; $invalidCombatRows = 0; $previousCombat = $null; $lastCombatSeconds = -1.0
    if (Test-Path -LiteralPath $combatPath) {
        Track $combatPath
        foreach ($row in Import-Csv -LiteralPath $combatPath -Delimiter "`t") {
            try {
                $time = Number $row.seconds
                $floor = [int]$row.floor; $room = [int]$row.room
                $enemies = [int]$row.enemies; $hp = Number $row.hp
                if (-not [double]::IsFinite($time) -or $time -le $lastCombatSeconds -or
                    $floor -lt 1 -or $room -lt 0 -or $enemies -lt 0 -or
                    -not [double]::IsFinite($hp) -or $row.phase -notin @('fight','walk')) {
                    throw 'Invalid combat sample'
                }
                $current = [pscustomobject]@{seconds=$time; floor=$floor; room=$room
                    fight=($row.phase -eq 'fight' -and $enemies -gt 0 -and $hp -gt 0)}
                $combatRows++; $lastCombatSeconds = $time
                if ($null -ne $previousCombat -and $previousCombat.fight -and $current.fight -and
                    $previousCombat.floor -eq $floor -and $previousCombat.room -eq $room -and
                    $time - $previousCombat.seconds -le 0.75) {
                    $combatWindows.Add([pscustomobject]@{start=$previousCombat.seconds; end=$time
                        floor=$floor; room=$room})
                }
                $previousCombat = $current
            } catch { $invalidCombatRows++; $previousCombat = $null }
        }
        $windowIndex = 0
        foreach ($frame in $frames) {
            while ($windowIndex -lt $combatWindows.Count -and
                $combatWindows[$windowIndex].end -lt $frame.seconds) { $windowIndex++ }
            if ($windowIndex -ge $combatWindows.Count) { break }
            $window = $combatWindows[$windowIndex]
            if (-not $frame.loading -and $frame.seconds - $frame.deltaMs / 1000.0 -ge $window.start -and
                $frame.seconds -le $window.end) {
                $combatFrames.Add($frame)
            }
        }
    } else { $gaps.Add('combat.tsv missing; bracketed combat timing unknown') }
    if ($invalidCombatRows) { $gaps.Add("Invalid combat rows: $invalidCombatRows") }
    $logPath = Join-Path $dir 'BepInEx/LogOutput.log'
    if (-not (Test-Path -LiteralPath $logPath)) { $logPath = Join-Path $dir 'player.log' }
    $links = @(); $profiles = @(); $diags = @(); $bursts = @(); $phases = @(); $types = @(); $errors = @(); $combatParts = @()
    $cpuReports = [Collections.Generic.List[object]]::new()
    $invalidCpuReports = 0
    if (Test-Path -LiteralPath $logPath) {
        Track $logPath
        $linksList = [Collections.Generic.List[object]]::new()
        $profileList = [Collections.Generic.List[object]]::new()
        $diagList = [Collections.Generic.List[object]]::new()
        $burstList = [Collections.Generic.List[object]]::new()
        $phaseList = [Collections.Generic.List[object]]::new()
        $typeList = [Collections.Generic.List[object]]::new()
        $combatPartList = [Collections.Generic.List[object]]::new()
        $lineNo = 0
        foreach ($line in [IO.File]::ReadLines($logPath)) {
            $lineNo++
            if ($line -match '\bPERF frames=') {
                try {
                    if ($line -notmatch '\bPERF frames=(\d+).*\| processCpuMs p50=(\S+) p95=(\S+) max=(\S+) descheduled=(\d+) gc0=(\d+) gcStalls=(\d+) otherStalls=(\d+)') {
                        throw 'Invalid PERF CPU report'
                    }
                    $r = [ordered]@{line=$lineNo; reportedFrames=[long]$Matches[1]
                        p50Ms=(Number $Matches[2]); p95Ms=(Number $Matches[3]); maxMs=(Number $Matches[4])
                        classifiedDescheduled=[long]$Matches[5]; gc0=[long]$Matches[6]
                        classifiedGcStalls=[long]$Matches[7]; classifiedOtherStalls=[long]$Matches[8]}
                    foreach ($key in @('p50Ms','p95Ms','maxMs')) {
                        if (-not [double]::IsFinite($r[$key]) -or $r[$key] -lt 0) { throw 'Invalid CPU value' }
                    }
                    if ($r.p50Ms -gt $r.p95Ms -or $r.p95Ms -gt $r.maxMs) { throw 'Invalid CPU distribution' }
                    $cpuReports.Add([pscustomobject]$r)
                } catch { $invalidCpuReports++ }
            }
            if ($line -match 'LINK tag=(\S+) link=(\S+) peers=(\d+)(.*)$') {
                $r = [ordered]@{line=$lineNo; state=$Matches[2]; peers=[int]$Matches[3]}
                foreach ($kv in [regex]::Matches($Matches[4], '(rxMs|rtt|txMs|sent|dec|self)=(-?[\d.]+)')) {
                    $r[$kv.Groups[1].Value] = Number $kv.Groups[2].Value
                }
                $linksList.Add([pscustomobject]$r)
            }
            if ($line -match 'PROFILE window=') {
                $r = [ordered]@{line=$lineNo}
                foreach ($kv in [regex]::Matches($line, '(\w+)=([\d.]+)')) {
                    $r[$kv.Groups[1].Value] = Number $kv.Groups[2].Value
                }
                $profileList.Add([pscustomobject]$r)
            }
            if ($line -match 'PROFILE   phases:(.*)') {
                foreach ($kv in [regex]::Matches($Matches[1], '(\S+)=([\d.]+)ms')) {
                    $phaseList.Add([pscustomobject]@{line=$lineNo; phase=$kv.Groups[1].Value; ms=(Number $kv.Groups[2].Value)})
                }
            }
            if ($line -match 'PROFILE   type=(0x[0-9A-F]+) n=(\d+) bytes=(\d+) total=([\d.]+)ms max=([\d.]+)ms') {
                $typeList.Add([pscustomobject]@{line=$lineNo; type=$Matches[1]; count=[long]$Matches[2]
                    bytes=[long]$Matches[3]; totalMs=(Number $Matches[4]); maxMs=(Number $Matches[5])})
            }
            if ($line -match 'PROFILE   combat-part=(\w+) n=(\d+) total=([\d.]+)ms max=([\d.]+)ms peakFrame=(\d+)') {
                $combatPartList.Add([pscustomobject]@{line=$lineNo; part=$Matches[1]; count=[long]$Matches[2]
                    totalMs=(Number $Matches[3]); maxMs=(Number $Matches[4]); peakFrame=[long]$Matches[5]})
            } elseif ($line -match 'PROFILE   combat-parts\(name,n,totalMs,maxMs,peakFrame\):\s+(.+)$') {
                foreach ($tuple in $Matches[1] -split '\s+') {
                    if ($tuple -match '^(\w+),([0-9]+),([0-9]+\.[0-9]{3}),([0-9]+\.[0-9]{3}),(-?[0-9]+)$') {
                        $combatPartList.Add([pscustomobject]@{line=$lineNo; part=$Matches[1]; count=[long]$Matches[2]
                            totalMs=(Number $Matches[3]); maxMs=(Number $Matches[4]); peakFrame=[long]$Matches[5]})
                    }
                }
            }
            if ($line -match '(BURST-PLUGIN|STALL-OURS) frame=([\d.]+)ms plugin=([\d.]+)ms cpu=([\d.]+ms|unknown) phases:(.*)') {
                $burstList.Add([pscustomobject]@{line=$lineNo; kind=$Matches[1]; frameMs=(Number $Matches[2])
                    pluginMs=(Number $Matches[3]); cpuMs=$(if ($Matches[4] -eq 'unknown') { $null } else { Number $Matches[4].Substring(0, $Matches[4].Length - 2) })
                    cpuValueReported=($Matches[4] -ne 'unknown'); phases=$Matches[5]})
            }
            if ($line -match '\[diag\]') {
                $r = [ordered]@{line=$lineNo}
                if ($line -match 'send=try(\d+):err(\d+):notConn(\d+):wouldBlk(\d+):badPkt(\d+):drop(\d+)') {
                    $r.sendTry=[long]$Matches[1]; $r.sendErrors=[long]$Matches[2]; $r.notConnected=[long]$Matches[3]
                    $r.wouldBlock=[long]$Matches[4]; $r.badPacket=[long]$Matches[5]; $r.sendDrops=[long]$Matches[6]
                }
                if ($line -match ', lost=([^,]+), hbNoCount=(\d+)') {
                    $r.lossText=$Matches[1]; $r.hbNoCount=[long]$Matches[2]
                }
                $diagList.Add([pscustomobject]$r)
            }
        }
        $links=@($linksList); $profiles=@($profileList); $diags=@($diagList)
        $bursts=@($burstList); $phases=@($phaseList); $types=@($typeList)
        $combatParts=@($combatPartList)
    } else { $gaps.Add('Plugin/player log missing') }
    # Scan both logs for native crashes, but keep source lines, not a deduplicated incident count.
    foreach ($path in @($logPath, (Join-Path $dir 'player.log')) | Select-Object -Unique) {
        if (-not (Test-Path -LiteralPath $path)) { continue }
        if ($path -ne $logPath) { Track $path }
        $n = 0
        foreach ($line in [IO.File]::ReadLines($path)) {
            $n++
            if ($line -match '(?i)Exception|Crash!!!|Fatal error|\[Error\s*:') {
                $errors += [pscustomobject]@{file=[IO.Path]::GetRelativePath($root,$path); line=$n; text=$line}
            }
        }
    }
    $connected = @($links | Where-Object { $_.state -eq 'Connected' -and $_.peers -gt 0 })
    $afterConnect = @()
    if ($connected.Count) { $afterConnect = @($links | Where-Object { $_.line -ge $connected[0].line }) }
    if (-not $links.Count) { $gaps.Add('LINK samples missing; connection quality unknown') }
    elseif (-not $connected.Count) { $gaps.Add('No connected LINK sample; post-connect stability unknown') }
    if (-not $profiles.Count) { $gaps.Add('PROFILE windows missing; queue/work attribution unknown') }
    $responses = @()
    $responsePath = Join-Path $dir 'combat-response-events.tsv'
    if (Test-Path -LiteralPath $responsePath) {
        Track $responsePath
        $responses = @(Import-Csv -LiteralPath $responsePath -Delimiter "`t" | ForEach-Object {
            try {
            if ([long]$_.frequency -gt 0 -and [long]$_.requestTick -gt 0 -and [long]$_.requestTick -le [long]$_.sampleTick -and
                [long]$_.sampleTick -le [long]$_.effectTick) {
                [pscustomobject]@{kind=$_.kind; floor=$_.floor
                    requestToSampleMs=1000.0*([long]$_.sampleTick-[long]$_.requestTick)/[long]$_.frequency
                    sampleToEffectMs=1000.0*([long]$_.effectTick-[long]$_.sampleTick)/[long]$_.frequency
                    requestToEffectMs=1000.0*([long]$_.effectTick-[long]$_.requestTick)/[long]$_.frequency}
            } else { $gaps.Add('Invalid combat response timing row') }
            } catch { $gaps.Add('Invalid combat response timing row') }
        })
    }
    $cameraRows = @(); $invalidCameraRows = 0
    $cameraPath = Join-Path $dir 'room-camera.tsv'
    if (Test-Path -LiteralPath $cameraPath) {
        Track $cameraPath
        $cameraRows = @(foreach ($row in Import-Csv -LiteralPath $cameraPath -Delimiter "`t") {
            try {
                $values = @{}
                foreach ($key in @('roomX','roomY','width','height','centerX','centerY','zoom','viewWidth','viewHeight')) {
                    $values[$key] = Number $row.$key
                    if (-not [double]::IsFinite($values[$key])) { throw 'Invalid camera geometry' }
                }
                foreach ($key in @('width','height','zoom','viewWidth','viewHeight')) {
                    if ($values[$key] -le 0) { throw 'Invalid camera size' }
                }
                if ($row.cornersInside -notin @('True','False') -or [int]$row.frame -lt 0 -or [int]$row.floor -lt 1) {
                    throw 'Invalid camera observation'
                }
                $stamp = [DateTimeOffset]::ParseExact($row.wallClock, 'o', $invariant)
                $values.frame = [int]$row.frame; $values.floor = [int]$row.floor
                $values.wallClock = $stamp.ToString('o', $invariant)
                $values.cornersInside = $row.cornersInside -eq 'True'
                [pscustomobject]$values
            } catch { $invalidCameraRows++ }
        })
    }
    $cameraSummary = [ordered]@{records=$cameraRows.Count; invalidRows=$invalidCameraRows
        cornersOutside=$(if ($cameraRows.Count) { @($cameraRows | Where-Object { -not $_.cornersInside }).Count } else { $null })
        rooms=@($cameraRows | Group-Object floor,roomX,roomY,width,height,centerX,centerY,zoom,viewWidth,viewHeight |
            ForEach-Object { [pscustomobject]@{samples=$_.Count; geometry=$_.Group[0]} })}
    if ($invalidCameraRows) { $gaps.Add("Invalid room camera rows: $invalidCameraRows") }
    if ($result.cameraView -eq 'room' -and -not $cameraRows.Count) {
        $gaps.Add('Room camera observations missing; whole-room coverage unknown')
    }
    $phaseSummary = @($phases | Group-Object phase | ForEach-Object {
        [pscustomobject]@{phase=$_.Name; totalReportedMs=($_.Group | Measure-Object ms -Sum).Sum}
    } | Sort-Object totalReportedMs -Descending)
    $typeSummary = @($types | Group-Object type | ForEach-Object {
        [pscustomobject]@{type=$_.Name; totalReportedMs=($_.Group | Measure-Object totalMs -Sum).Sum
            peakHandlerMs=($_.Group | Measure-Object maxMs -Maximum).Maximum}
    } | Sort-Object totalReportedMs -Descending)
    $combatSummary = @($combatParts | Group-Object part | ForEach-Object {
        $peak = $_.Group | Sort-Object maxMs -Descending | Select-Object -First 1
        [pscustomobject]@{part=$_.Name; count=($_.Group | Measure-Object count -Sum).Sum
            totalReportedMs=($_.Group | Measure-Object totalMs -Sum).Sum
            peakMs=$peak.maxMs; peakFrame=$peak.peakFrame; peakLogLine=$peak.line}
    } | Sort-Object totalReportedMs -Descending)
    if (-not $combatParts.Count) { $gaps.Add('Combat subphase samples missing; detailed attribution unknown') }
    if ($invalidCpuReports) { $gaps.Add("Invalid PERF CPU reports: $invalidCpuReports") }
    if (-not $cpuReports.Count) { $gaps.Add('PERF CPU reports missing; counter distributions unknown') }
    # PERF is cumulative, not a series of independent measurement windows.
    $cpuSummary = [ordered]@{reports=$cpuReports.Count; invalidReports=$invalidCpuReports
        latest=($cpuReports | Select-Object -Last 1); cpuSampleCount=$null}
    # #238: a pure observation block - no threshold, no verdict. The counters are per-frame deltas of
    # the runtime's own totals; an empty group means "unknown", never zero.
    $auxKnown = @($frames | Where-Object { $null -ne $_.gc1Delta -and $null -ne $_.gc2Delta })
    $auxGen1 = @($auxKnown | Where-Object gc1Delta -gt 0)
    $auxGen2 = @($auxKnown | Where-Object gc2Delta -gt 0)
    $heapDeltas = @($frames | Where-Object { $null -ne $_.heapDelta } | ForEach-Object heapDelta)
    $frameGcMajor = [ordered]@{knownIntervals=$auxKnown.Count; gen1Intervals=$auxGen1.Count
        gen1Collections=$(if ($auxKnown.Count) { ($auxKnown | Measure-Object gc1Delta -Sum).Sum } else { $null })
        gen2Intervals=$auxGen2.Count
        gen2Collections=$(if ($auxKnown.Count) { ($auxKnown | Measure-Object gc2Delta -Sum).Sum } else { $null })
        peakHeapGrowthBytes=$(if ($heapDeltas.Count) { ($heapDeltas | Measure-Object -Maximum).Maximum } else { $null })
        peakHeapShrinkBytes=$(if ($heapDeltas.Count) { ($heapDeltas | Measure-Object -Minimum).Minimum } else { $null })}
    $end = [ordered]@{role=$role; gaps=@($gaps); invalidFrameRows=$invalidFrames; unobservedFrameNumbers=$frameGaps
        frames=[ordered]@{all=(FrameSummary $frames); loading=(FrameSummary @($frames | Where-Object loading))
            notLoading=(FrameSummary @($frames | Where-Object { -not $_.loading }))
            afterFirstFloorReadyNotLoading=(FrameSummary $floorFrames)
            bracketedCombatNotLoading=(FrameSummary $combatFrames)}
        combatTiming=[ordered]@{validSamples=$combatRows; invalidSamples=$invalidCombatRows
            windows=$combatWindows.Count; maxSampleGapSeconds=0.75
            scope='Complete frame intervals bracketed by adjacent fight samples in the same floor/room; not an exhaustive combat trace.'}
        floorReadySeconds=$floorReady; topSpikes=$spikes; floorTopSpikes=$floorSpikes; roomCamera=$cameraSummary
        timingCoverage=$timingCoverage
        frameGc=[ordered]@{invalidCounters=$invalidGcRows; all=(FrameGcSummary $frames)
            afterFirstFloorReadyNotLoading=(FrameGcSummary $floorFrames)
            bracketedCombatNotLoading=(FrameGcSummary $combatFrames)}
        frameGcMajor=$frameGcMajor
        network=[ordered]@{linkSamples=$links.Count; connectedSamples=$connected.Count
            nonConnectedSamplesAfterFirstConnection=$(if ($connected.Count) {
                @($afterConnect | Where-Object { $_.state -ne 'Connected' -or $_.peers -eq 0 }).Count
            } else { $null })
            lastLink=$($links | Select-Object -Last 1)
            # LINK lines without the rx/rtt attributes are still valid connected rows.
            # Strict mode must not abort the whole native receipt merely because one such row
            # lacks the property; Distribution already ignores a null/empty input.
            rttMs=(Distribution @($connected | Where-Object { $_.PSObject.Properties['rtt'] -and $null -ne $_.rtt -and $_.rtt -ge 0 } | ForEach-Object rtt))
            rxAgeMs=(Distribution @($connected | Where-Object { $_.PSObject.Properties['rxMs'] -and $null -ne $_.rxMs -and $_.rxMs -ge 0 } | ForEach-Object rxMs))
            peakSendErrors=(Peak $diags sendErrors); peakSendDrops=(Peak $diags sendDrops)
            peakWouldBlock=(Peak $diags wouldBlock); peakHbNoCount=(Peak $diags hbNoCount)
            # Same strict-mode rule as Peak: a diag row only carries lossText when the lost= shape matched,
            # and an empty result set must yield $null instead of a property read on $null.
            latestLossText=$(@($diags | Where-Object { $_ -ne $null -and $_.PSObject.Properties['lossText'] }
                | Select-Object -Last 1) | ForEach-Object { $_.lossText } | Select-Object -Last 1)
            peakKernelPendingBytes=(Peak $profiles kernelPendingBytesMax)
            peakPumpOverflow=(Peak $profiles pumpOverflow); peakPumpHardStop=(Peak $profiles pumpHardStop)}
        profiler=[ordered]@{reportedWindows=$profiles.Count; phases=$phaseSummary; topTypes=$typeSummary; combatParts=$combatSummary
            bursts=$bursts; peakPluginBurstMs=(Peak $bursts pluginMs); processCpu=$cpuSummary}
        stability=[ordered]@{runtimeErrorLines=$errors; runFailure=$result.failure; faultCheckCompleted=$result.faultCheckCompleted}
        response=[ordered]@{recordedActions=$responses.Count; hardwareLatencyMeasured=$false; actions=$responses}}
    $ends += [pscustomobject]$end
    $profiles | Export-Csv -LiteralPath (Join-Path $out "$role-profile-windows.csv") -NoTypeInformation -Encoding utf8
    $links | Export-Csv -LiteralPath (Join-Path $out "$role-link-samples.csv") -NoTypeInformation -Encoding utf8
    $combatParts | Export-Csv -LiteralPath (Join-Path $out "$role-combat-parts.csv") -NoTypeInformation -Encoding utf8
    $cpuReports | Export-Csv -LiteralPath (Join-Path $out "$role-cpu-reports.csv") -NoTypeInformation -Encoding utf8
    $frames | Select-Object frame,seconds,deltaMs,loading,gc0,gc0Delta,gc1,gc1Delta,gc2,gc2Delta,heapBytes,heapDelta |
        Export-Csv -LiteralPath (Join-Path $out "$role-frame-gc.csv") -NoTypeInformation -Encoding utf8
    $combatWindows | Export-Csv -LiteralPath (Join-Path $out "$role-combat-windows.csv") -NoTypeInformation -Encoding utf8
    $combatFrames | Select-Object frame,seconds,deltaMs,loading,gc0,gc0Delta,gc1,gc1Delta,gc2,gc2Delta,heapBytes,heapDelta |
        Export-Csv -LiteralPath (Join-Path $out "$role-combat-frame-gc.csv") -NoTypeInformation -Encoding utf8
}
$frameTimingTotals = @($frameTimingRoles | ForEach-Object { [int]$_.rows } | Measure-Object -Sum)
$frameTimingRowsSum = if ($frameTimingTotals.Count -gt 0 -and $null -ne $frameTimingTotals[0].Sum) { [int]$frameTimingTotals[0].Sum } else { 0 }
$frameTimingSummary = if (-not [bool]$result.frameTiming) {
    [ordered]@{requested=$false; frameRows=0; status='disabled'; roles=@($frameTimingRoles)}
} else {
    $headerOnly = @($frameTimingRoles | Where-Object { [int]$_.rows -eq 0 }).Count -gt 0
    [ordered]@{requested=$true; frameRows=$frameTimingRowsSum; status=$(if ($headerOnly) {'header-only'} else {'ok'}); roles=@($frameTimingRoles)}
}
$summary = [ordered]@{schema=8; run=$root; runStatus=$result.status; productHash=$result.productHash; frameTiming=$frameTimingSummary; missingFrameFields=@()
    transportScope=$(if (-not ($result.launched -gt 0)) {'not exercised; no game launched'}
        elseif ($result.isolationOnly) {'startup isolation only; no multiplayer exercise'}
        elseif ($result.relayRoot) {'relay; verify relay receipts separately'}
        else {'local UDP; not Steam/public-network acceptance'})
    mode=[ordered]@{isolationOnly=$result.isolationOnly; fullRun=$result.fullRun; combatResponse=$result.combatResponse
        clock=$result.remotePoseClock; graphics=$result.graphicsThreading; capture=$result.screenshotCapture
        graphicsBackend=$(if ($result.graphicsBackend) {$result.graphicsBackend} else {'native'})
        cameraView=$(if ($result.cameraView) {$result.cameraView} else {'native'})
        perfCountersRequested=$result.perfCounters}
    limitations=@('LateUpdate intervals are not GPU presentation timings.'
        'Frame distributions contain completed recorded intervals only. A terminal stall may never emit its next interval; equal heartbeat and timing frame numbers do not prove complete time coverage.'
        'A watchdog failure string does not measure stall duration or its GC delta. Heartbeat frame gaps are evidence gaps, not invented frame timings.'
        'Not-loading and floor-ready frames include pauses/intros and are not pure combat samples.'
        'Percentiles use nearest rank on raw intervals, never averages of reported window percentiles.'
        'LINK RTT is a sampled application estimate; no hardware or cross-machine latency inference.'
        'Loss is baseline-clamped peer self-report, not a complete loss rate; missing tails invalidate zero-loss claims.'
        'pumpHardStop is cumulative receive-budget exhaustion, not packet loss; peaks are not summed.'
        'PROFILE phase sums and top-six message types cover reported windows only; absence proves no zero cost.'
        'Combat subphases are nested in combat totals, not additive plugin cost; peaks retain their native frame identity.'
        'CPU=0 burst diagnostics cannot establish CPU, GC, GPU or scheduler causality.'
        'Perf counters requested is launch configuration, not proof of valid CPU/GC samples; differing counter modes are not identical performance conditions.'
        'PERF CPU values are cumulative whole-process 1ms-bucket estimates, not raw main-thread timings; CPU sample count is not emitted.'
        'CPU/GC sampling skips loading; the next sample can span that skipped interval. Classified stall counters are heuristic, not proven causes.'
        'Per-frame GC0 deltas compare consecutive valid LateUpdate observations only; gaps, missing counters and resets remain unknown.'
        'Per-frame gen1/gen2 and managed-heap deltas follow the same adjacent-row rule; a non-generational runtime reports gen1/gen2 as zero, so zero there does not prove the absence of a full collection.'
        'The managed-heap delta is the net change of GC.GetTotalMemory(false) between two frames, not the bytes allocated in one frame; it can be negative and it excludes native allocations.'
        'A collection overlapping a long interval is correlation, not its duration or cause; no GC or scheduling intervention is performed.'
        'A diagnostic graphics backend is not the default graphics path; never mix different backends into performance acceptance.'
        'Room-camera runs change rendering coverage and cannot be mixed with native-camera performance baselines.'
        'Room-camera geometry and corner coverage are not timestamp-aligned sprite, projectile or HUD parity evidence.'
        'Failed/truncated runs and sparse actions cannot satisfy ABBA or full-run acceptance.')
    roles=$ends}
$summary | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $out 'summary.json') -Encoding utf8
$inventory | Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding utf8
$md = [Collections.Generic.List[string]]::new()
$md.Add('# 本轮体验分析')
$md.Add('')
$md.Add("运行结果：$($result.status)；产品：$($result.productHash)")
$md.Add("失败原因：$($result.failure)")
$md.Add("运行范围：$($summary.transportScope)")
$md.Add("测试镜头：$($summary.mode.cameraView)；整房间镜头会改变渲染范围，不能与原镜头混作同条件性能对比。")
$md.Add("请求图形后端：$($summary.mode.graphicsBackend)；实际后端以各端 graphics-runtime.json 为准，诊断后端不能代替默认路径验收。")
$counterMode = if ($null -eq $summary.mode.perfCountersRequested) {'未知（旧回执未记录）'}
    elseif ($summary.mode.perfCountersRequested) {'请求开启，仍需核实原始计数'}
    else {'未请求开启，CPU/GC 零值不得作归因证据'}
$md.Add("CPU/GC 计数模式：$counterMode；不同计数模式需单独标注，不混作同条件对照。")
$md.Add('本报告完成不代表测试通过；本地 UDP 不等于 Steam/公网验证。')
foreach ($end in $ends) {
    $md.Add('')
    $md.Add("## $($end.role) 端")
    $roleFrameTiming = @($frameTimingRoles | Where-Object { $_.role -eq $end.role })
    if ($roleFrameTiming.Count -gt 0) {
        $md.Add("帧表：请求=$($roleFrameTiming[0].requested)；数据行=$($roleFrameTiming[0].rows)；状态=$($roleFrameTiming[0].status)")
    }
    if ($summary.mode.cameraView -eq 'room') {
        $camera = $end.roomCamera
        $md.Add("整房间镜头：有效记录 $($camera.records)，无效记录 $($camera.invalidRows)，几何分组 $($camera.rooms.Count)，四角未全入画 $($camera.cornersOutside)。空值表示未知；不据此认定同刻弹幕、材质或 HUD 一致。")
    }
    $md.Add('| 帧区间 | 样本数 | 等效 FPS | p95 ms | p99 ms | 最长 ms | >50 ms | >100 ms |')
    $md.Add('| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |')
    foreach ($scope in $end.frames.Keys) {
        $f = $end.frames[$scope]
        if ($null -eq $f) { $md.Add("| $scope | 无数据 | | | | | | |"); continue }
        $md.Add(('| {0} | {1} | {2} | {3} | {4} | {5} | {6} | {7} |' -f
            $scope,(FrameText $f 'count' 'int'),(FrameText $f 'fpsFromMeanInterval' 'F2'),
            (FrameText $f 'p95' 'F2'),(FrameText $f 'p99' 'F2'),(FrameText $f 'max' 'F2'),
            (FrameText $f 'over50Ms' 'int'),(FrameText $f 'over100Ms' 'int')))
    }
    $coverage = $end.timingCoverage
    $md.Add("计时尾部：最后有效帧 $($coverage.lastRecordedFrame)，最后心跳帧 $($coverage.heartbeatFrame)，心跳领先帧数 $($coverage.heartbeatAheadOfRecordedFrames)；空值表示未知。帧号相等也不能证明末尾时间已完整采样。")
    if ($coverage.watchdogStallReported) {
        $md.Add('本端被看门狗判定帧心跳停滞。上表只含已完成并落盘的帧区间，不能用最长已记录帧代替完整卡死时长，也不能给未完成区间补算 GC；失败字符串本身不提供准确时长。')
    }
    $gc = $end.frameGc.afterFirstFloorReadyNotLoading
    $md.Add("进层后非加载 GC 对齐：有效区间 $($gc.knownIntervals)，未知区间 $($gc.unknownIntervals)，观测到的 GC0 次数 $($gc.observedCollections)。")
    if ($gc.knownIntervals) {
        $md.Add("区间内发生 GC / 未发生 GC 的 >50ms 帧数：$(FrameText $gc.withCollection 'over50Ms' 'int') / $(FrameText $gc.withoutCollection 'over50Ms' 'int')。空值表示该组无样本，不等于零；相关性不证明 GC 是原因，也不代表 GC 暂停时长。")
    }
    $major = $end.frameGcMajor
    $md.Add("全帧代际/托管堆对齐：有效区间 $($major.knownIntervals)；gen1 递增区间 $($major.gen1Intervals)（合计 $($major.gen1Collections)），gen2 递增区间 $($major.gen2Intervals)（合计 $($major.gen2Collections)）；单帧托管堆最大净增 $($major.peakHeapGrowthBytes) 字节、最大净减 $($major.peakHeapShrinkBytes) 字节。空值表示未知；非分代运行时不产生 gen1/gen2 计数，恒零不能当作没有大代 GC 的证据。")
    $combatGc = $end.frameGc.bracketedCombatNotLoading
    $md.Add("Bracketed combat: $($end.combatTiming.windows) windows, maximum adjacent sample gap 0.75s; same room/floor and both endpoints fighting. Excludes loading, malformed sample boundaries and frame intervals crossing a window edge. This is a conservative subset, not every combat frame.")
    $md.Add("Bracketed combat >50ms intervals with / without GC0: $(FrameText $combatGc.withCollection 'over50Ms' 'int') / $(FrameText $combatGc.withoutCollection 'over50Ms' 'int'). Correlation is not allocation or pause-time attribution.")
    $net=$end.network
    $md.Add("连接采样 $($net.linkSamples) 条，Connected $($net.connectedSamples) 条；首连后非连接采样 $($net.nonConnectedSamplesAfterFirstConnection) 条。")
    if ($net.rttMs) { $md.Add(('应用 RTT p50/p95/max：{0:F1}/{1:F1}/{2:F1} ms；接收年龄 max：{3} ms。' -f $net.rttMs.p50,$net.rttMs.p95,$net.rttMs.max,$net.rxAgeMs.max)) }
    $md.Add("发送错误/丢弃峰值：$($net.peakSendErrors)/$($net.peakSendDrops)；内核待收峰值：$($net.peakKernelPendingBytes) bytes；应用溢出峰值：$($net.peakPumpOverflow)；预算用尽累计峰值：$($net.peakPumpHardStop)。空值表示未知。")
    $md.Add("最新损失诊断：$($net.latestLossText)；缺计数尾峰值：$($net.peakHbNoCount)。不据此宣称零丢包。")
    $md.Add('报告窗口内插件阶段耗时合计：' + (($end.profiler.phases | Select-Object -First 5 | ForEach-Object { "$($_.phase)=$($_.totalReportedMs) ms" }) -join '；'))
    $md.Add('报告窗口内主要消息（合计/单次峰值）：' + (($end.profiler.topTypes | Select-Object -First 5 | ForEach-Object { "$($_.type)=$($_.totalReportedMs)/$($_.peakHandlerMs) ms" }) -join '；'))
    if ($end.profiler.combatParts.Count) {
        $md.Add('combat 内部细分（合计/单次峰值/原生帧号，不与父项相加）：' + (($end.profiler.combatParts | ForEach-Object {
            "$($_.part)=$($_.totalReportedMs)/$($_.peakMs) ms/f$($_.peakFrame)"
        }) -join '；'))
    } else { $md.Add('combat 内部细分：未采到，不推断具体方法耗时。') }
    $cpu = $end.profiler.processCpu
    if ($cpu.latest) {
        $c = $cpu.latest
        $md.Add("CPU 累计报告 $($cpu.reports) 条，采用最后一条（日志行 $($c.line)）：进程 CPU p50/p95/max=$($c.p50Ms)/$($c.p95Ms)/$($c.maxMs) ms，GC0=$($c.gc0)。不累加报告，不以 reportedFrames=$($c.reportedFrames) 冒充 CPU 样本数。")
        $md.Add("原始启发式分类计数：descheduled=$($c.classifiedDescheduled)，gcStalls=$($c.classifiedGcStalls)，otherStalls=$($c.classifiedOtherStalls)。这些标签不是已经证实的卡顿原因。")
    } else { $md.Add('CPU/GC 累计报告：缺失；请求开启或日志中的零值不能补出计数证据。') }
    foreach ($spike in @($end.floorTopSpikes | Select-Object -First 3)) {
        $md.Add(('进层后非加载卡顿：frame={0}，t={1:F3}s，{2:F2}ms；此前日志：{3}' -f
            $spike.frame,$spike.seconds,$spike.deltaMs,(($spike.precedingTrace | ForEach-Object { "$($_.seconds)s $($_.text)" }) -join '；')))
    }
    $md.Add("运行时异常相关日志行：$($end.stability.runtimeErrorLines.Count)；Windows 故障查询完成：$($end.stability.faultCheckCompleted)。异常行不是去重事故数。")
    $md.Add("已落盘强化动作：$($end.response.recordedActions)；仅软件输入采样，不是硬件延迟，不补足失败轮缺失样本。")
    foreach ($gap in $end.gaps) { $md.Add("证据缺口：$gap") }
    $f=$end.frames.afterFirstFloorReadyNotLoading
    $over50 = FrameField $f 'over50Ms'
    if ($over50 -isnot [string] -and $null -ne $over50 -and [double]$over50 -gt 0) {
        $md.Add('优化检查：对齐 floorTopSpikes 的原始帧和邻近事件，分辨加载收尾、截图、日志、首领出场与正常战斗；邻近事件不能直接认定为原因。')
    }
    if ($net.peakPumpHardStop -gt 0) { $md.Add('优化检查：核对接收预算与待收积压的时间关系，不能通过扩大预算把排队转移为主线程卡顿。') }
    if ($end.profiler.peakPluginBurstMs -gt 8) { $md.Add('优化检查：优先实测上述高耗时阶段及消息处理器；当前 CPU 数据不足，不将墙钟峰值直接解释为计算瓶颈。') }
}
$md.Add('')
$md.Add('## 统计边界')
foreach ($note in $summary.limitations) { $md.Add("- $note") }
$missingFrameFields = @($script:MissingFrameFields | Sort-Object -Unique)
if ($missingFrameFields.Count -gt 0) {
    $md.Add('缺字段读数（显式未知，不补零）：' + ($missingFrameFields -join ', '))
} else {
    $md.Add('缺字段读数（显式未知，不补零）：none')
}
$summary['missingFrameFields'] = $missingFrameFields
$summary | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $out 'summary.json') -Encoding utf8
$md | Set-Content -LiteralPath (Join-Path $out 'report.md') -Encoding utf8
Write-Output "EXPERIENCE_REPORT $out"
