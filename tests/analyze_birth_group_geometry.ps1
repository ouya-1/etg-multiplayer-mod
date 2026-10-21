#requires -Version 7.0
# #248 birth-group geometry / visibility analyzer (offline, read-only over run artifacts).
# Case: enemy-ring (primary; radius/angle geometry) or birth-group-wave (centroid-relative geometry).
# Output: analyzer-result.json. Exit: PASS 0 / FAIL 1 / PARTIAL or UNCOVERED 2.
# Attribution: issue 248 reuses the #25 ring input; #25 is neither closed nor re-judged here.
[CmdletBinding()]
param(
    [ValidateSet('enemy-ring', 'birth-group-wave')][string]$Case = 'enemy-ring',
    [ValidateRange(2, 512)][int]$Count = 48,
    [string]$HostRun,
    [string]$ClientRun,
    [string]$Out,
    [switch]$SelfTest
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$PW = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$script:Inv = [Globalization.CultureInfo]::InvariantCulture

$script:Thresholds = [ordered]@{
    radius = 2.8
    radiusTolerance = 0.10
    radiusSensitivity = 0.0756
    spacingTolerance = 0.05
    angleToleranceDeg = 2.0
    hostDeltaTolerance = 0.05
    hostDelayFrames = 2
    displayTimeSpreadLimit = 0.0166667
    stallCoverageMinimum = 0.90
    teleportFactor = 2.0
    reversalHysteresis = 0.0625
    waveCentroidRelativeMax = 0.0625
    waveCentroidRelativeP95 = 0.03125
    presentationDelayMs = 75.0
    networkWindowMs = 100.0
}

function Get-PropertyValue($row, [string]$name) {
    if ($null -eq $row) { return $null }
    $i = $row.Index[$name]
    if ($null -eq $i) { return $null }
    if ($i -ge $row.Cells.Length) { return $null }
    return $row.Cells[$i]
}
function ConvertTo-Number($value) {
    if ($null -eq $value) { return $null }
    $text = [string]$value
    if ($text.Length -eq 0) { return $null }
    $parsed = 0.0
    if ([double]::TryParse($text, [Globalization.NumberStyles]::Float, $script:Inv, [ref]$parsed)) { return $parsed }
    return $null
}
function Read-Delimited([string]$path, [string]$separator = ',') {
    if ([string]::IsNullOrWhiteSpace($path)) { return $null }
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    $lines = [IO.File]::ReadAllLines($path)
    if ($lines.Length -lt 2) { return $null }
    $header = $lines[0] -split [regex]::Escape($separator)
    $index = @{}
    for ($i = 0; $i -lt $header.Length; $i++) { $index[$header[$i].Trim()] = $i }
    $rows = New-Object System.Collections.Generic.List[object]
    for ($n = 1; $n -lt $lines.Length; $n++) {
        $text = $lines[$n]
        if ([string]::IsNullOrWhiteSpace($text)) { continue }
        $cells = $text -split [regex]::Escape($separator)
        $rows.Add([pscustomobject]@{ Cells = $cells; Index = $index })
    }
    return [pscustomobject]@{ Header = $header; Index = $index; Rows = $rows }
}
function Get-Percentile {
    param([double[]]$values, [double]$p)
    if ($null -eq $values -or $values.Length -eq 0) { return $null }
    $sorted = [double[]]$values.Clone()
    [Array]::Sort($sorted)
    if ($sorted.Length -eq 1) { return $sorted[0] }
    $position = ([double]$sorted.Length - 1.0) * $p
    $lower = [int][Math]::Floor($position)
    $upper = [int][Math]::Ceiling($position)
    if ($lower -eq $upper) { return $sorted[$lower] }
    $weight = $position - $lower
    return $sorted[$lower] * (1.0 - $weight) + $sorted[$upper] * $weight
}
function Add-Check {
    param([string]$axis, [string]$name, [bool]$ok, $measured)
    $script:Ctx.Checks[$axis]++
    if (-not $ok) { $script:Ctx.Fails[$axis] += $name }
    $script:Ctx.Details.Add([pscustomobject]@{ axis = $axis; check = $name; ok = $ok; kind = 'check'; measured = $measured })
}
function Add-Uncovered {
    param([string]$axis, [string]$code, $measured)
    $script:Ctx.Uncov[$axis] += $code
    $script:Ctx.Details.Add([pscustomobject]@{ axis = $axis; check = $code; ok = $false; kind = 'uncovered'; measured = $measured })
}
function Add-Evidence {
    param([string]$axis, [string]$name, $measured)
    $script:Ctx.Details.Add([pscustomobject]@{ axis = $axis; check = $name; ok = $true; kind = 'evidence'; measured = $measured })
}
function Add-Summary {
    param([string]$axis, [string]$name, $measured)
    $script:Ctx.Details.Add([pscustomobject]@{ axis = $axis; check = $name; ok = $true; kind = 'summary'; measured = $measured })
}
function Resolve-RunFile {
    param([string]$root, [string]$name)
    if ([string]::IsNullOrWhiteSpace($root)) { return $null }
    $path = Join-Path $root $name
    if (Test-Path -LiteralPath $path) { return $path }
    return $null
}
function Get-RunArtifacts {
    param([string]$root)
    return [ordered]@{
        Birth = Read-Delimited (Resolve-RunFile $root 'birth-group.csv')
        Counters = Read-Delimited (Resolve-RunFile $root 'birth-group-counters.csv')
        Stall = Read-Delimited (Resolve-RunFile $root 'stall-probe.csv')
        Events = Read-Delimited (Resolve-RunFile $root 'projectile-case-events.tsv') '	'
        CaseJson = (Resolve-RunFile $root 'projectile-case.json')
    }
}
function Fit-Circle {
    param([double[]]$xs, [double[]]$ys)
    $n = $xs.Length
    if ($n -lt 3) { return $null }
    $sx = 0.0; $sy = 0.0; $sxx = 0.0; $syy = 0.0; $sxy = 0.0; $sxz = 0.0; $syz = 0.0; $sz = 0.0
    for ($i = 0; $i -lt $n; $i++) {
        $x = $xs[$i]; $y = $ys[$i]; $z = $x * $x + $y * $y
        $sx += $x; $sy += $y; $sxx += $x * $x; $syy += $y * $y; $sxy += $x * $y
        $sxz += $x * $z; $syz += $y * $z; $sz += $z
    }
    $matrix = @(
        @($sxx, $sxy, $sx, $sxz),
        @($sxy, $syy, $sy, $syz),
        @($sx, $sy, [double]$n, $sz)
    )
    for ($column = 0; $column -lt 3; $column++) {
        $pivot = $column
        for ($row = $column + 1; $row -lt 3; $row++) {
            if ([Math]::Abs($matrix[$row][$column]) -gt [Math]::Abs($matrix[$pivot][$column])) { $pivot = $row }
        }
        if ([Math]::Abs($matrix[$pivot][$column]) -lt 1e-12) { return $null }
        if ($pivot -ne $column) { $swap = $matrix[$column]; $matrix[$column] = $matrix[$pivot]; $matrix[$pivot] = $swap }
        $divisor = $matrix[$column][$column]
        for ($k = $column; $k -lt 4; $k++) { $matrix[$column][$k] = $matrix[$column][$k] / $divisor }
        for ($row = 0; $row -lt 3; $row++) {
            if ($row -eq $column) { continue }
            $factor = $matrix[$row][$column]
            if ([Math]::Abs($factor) -lt 1e-15) { continue }
            for ($k = $column; $k -lt 4; $k++) { $matrix[$row][$k] = $matrix[$row][$k] - $factor * $matrix[$column][$k] }
        }
    }
    $a = $matrix[0][3]; $b = $matrix[1][3]; $c = $matrix[2][3]
    $cx = $a / 2.0; $cy = $b / 2.0
    $radiusSquared = $c + $cx * $cx + $cy * $cy
    if ($radiusSquared -le 0) { return $null }
    return [pscustomobject]@{ cx = $cx; cy = $cy; r = [Math]::Sqrt($radiusSquared) }
}
function Wrap-Angle([double]$angle) {
    while ($angle -le -[Math]::PI) { $angle += 2.0 * [Math]::PI }
    while ($angle -gt [Math]::PI) { $angle -= 2.0 * [Math]::PI }
    return $angle
}
function Parse-Counters([string]$text) {
    $map = @{}
    if ([string]::IsNullOrWhiteSpace($text)) { return $map }
    foreach ($part in ($text -split ';')) {
        $trimmed = $part.Trim()
        if ($trimmed.Length -eq 0) { continue }
        $eq = $trimmed.IndexOf('=')
        if ($eq -lt 1) { continue }
        $map[$trimmed.Substring(0, $eq)] = $trimmed.Substring($eq + 1)
    }
    return $map
}
function New-AxisBuckets {
    return [ordered]@{ G0 = 0; G1 = 0; G2 = 0; G3 = 0; G4 = 0; G5 = 0 }
}

function Convert-BirthTable($table) {
    if ($null -eq $table) { return $null }
    $hasLive = $table.Index.ContainsKey('drainFrame') -and $table.Index.ContainsKey('sameFrame') -and
        $table.Index.ContainsKey('livePosSource') -and $table.Index.ContainsKey('inPrepared')
    $rows = New-Object System.Collections.Generic.List[object]
    foreach ($row in $table.Rows) {
        $item = [pscustomobject]@{
            Stage = [string](Get-PropertyValue $row 'stage')
            Frame = [int](ConvertTo-Number (Get-PropertyValue $row 'frame'))
            GroupKey = [uint32](ConvertTo-Number (Get-PropertyValue $row 'groupKey'))
            Id = [uint32](ConvertTo-Number (Get-PropertyValue $row 'id'))
            Ordinal = [int](ConvertTo-Number (Get-PropertyValue $row 'ordinal'))
            Total = [int](ConvertTo-Number (Get-PropertyValue $row 'total'))
            ChunkIndex = [int](ConvertTo-Number (Get-PropertyValue $row 'chunkIndex'))
            Time = ConvertTo-Number (Get-PropertyValue $row 'time')
            Px = ConvertTo-Number (Get-PropertyValue $row 'px')
            Py = ConvertTo-Number (Get-PropertyValue $row 'py')
            DisplayTime = ConvertTo-Number (Get-PropertyValue $row 'displayTime')
            DrainFrame = if ($hasLive) { ConvertTo-Number (Get-PropertyValue $row 'drainFrame') } else { $null }
            SameFrame = if ($hasLive) { ConvertTo-Number (Get-PropertyValue $row 'sameFrame') } else { $null }
            LiveX = if ($hasLive) { ConvertTo-Number (Get-PropertyValue $row 'liveX') } else { $null }
            LiveY = if ($hasLive) { ConvertTo-Number (Get-PropertyValue $row 'liveY') } else { $null }
            LivePosSource = if ($hasLive) { ConvertTo-Number (Get-PropertyValue $row 'livePosSource') } else { $null }
            LiveEnabled = if ($hasLive) { ConvertTo-Number (Get-PropertyValue $row 'liveEnabled') } else { $null }
            LiveRenderers = if ($hasLive) { ConvertTo-Number (Get-PropertyValue $row 'liveRenderers') } else { $null }
            InPrepared = if ($hasLive) { ConvertTo-Number (Get-PropertyValue $row 'inPrepared') } else { $null }
            RowIndex = 0
        }
        $rows.Add($item)
    }
    for ($i = 0; $i -lt $rows.Count; $i++) { $rows[$i].RowIndex = $i + 1 }
    return [pscustomobject]@{ HasLive = $hasLive; Rows = $rows }
}
function Convert-StallTable($table) {
    if ($null -eq $table) { return $null }
    $byId = @{}
    foreach ($row in $table.Rows) {
        $idValue = ConvertTo-Number (Get-PropertyValue $row 'id')
        if ($null -eq $idValue) { continue }
        $id = [uint32]$idValue
        $item = [pscustomobject]@{
            Frame = [int](ConvertTo-Number (Get-PropertyValue $row 'frame'))
            Seconds = ConvertTo-Number (Get-PropertyValue $row 'seconds')
            X = ConvertTo-Number (Get-PropertyValue $row 'x')
            Y = ConvertTo-Number (Get-PropertyValue $row 'y')
            Enabled = ConvertTo-Number (Get-PropertyValue $row 'enabled')
            RendererCount = ConvertTo-Number (Get-PropertyValue $row 'rendererCount')
            PosSource = ConvertTo-Number (Get-PropertyValue $row 'posSource')
            InHost = ConvertTo-Number (Get-PropertyValue $row 'inHost')
            InRemote = ConvertTo-Number (Get-PropertyValue $row 'inRemote')
            InPending = ConvertTo-Number (Get-PropertyValue $row 'inPending')
            InPrepared = ConvertTo-Number (Get-PropertyValue $row 'inPrepared')
            PreparedHidden = ConvertTo-Number (Get-PropertyValue $row 'preparedHidden')
        }
        if (-not $byId.ContainsKey($id)) { $byId[$id] = New-Object System.Collections.Generic.List[object] }
        $byId[$id].Add($item)
    }
    foreach ($key in @($byId.Keys)) { $byId[$key] = @($byId[$key] | Sort-Object Frame) }
    return $byId
}
function Convert-EventTable($table) {
    if ($null -eq $table) { return $null }
    $byId = @{}
    foreach ($row in $table.Rows) {
        $idValue = ConvertTo-Number (Get-PropertyValue $row 'id')
        if ($null -eq $idValue) { continue }
        $id = [uint32]$idValue
        $item = [pscustomobject]@{
            Stage = [string](Get-PropertyValue $row 'stage')
            Frame = [int](ConvertTo-Number (Get-PropertyValue $row 'frame'))
            Seconds = ConvertTo-Number (Get-PropertyValue $row 'seconds')
            Wave = ConvertTo-Number (Get-PropertyValue $row 'wave')
            Ordinal = ConvertTo-Number (Get-PropertyValue $row 'ordinal')
        }
        if (-not $byId.ContainsKey($id)) { $byId[$id] = New-Object System.Collections.Generic.List[object] }
        $byId[$id].Add($item)
    }
    return $byId
}
function Get-CaseWaveIds {
    param($eventMap)
    $map = @{}
    if ($null -eq $eventMap) { return $map }
    foreach ($key in $eventMap.Keys) {
        foreach ($event in $eventMap[$key]) {
            if ($event.Stage -eq 'source_created') {
                $map[$key] = [pscustomobject]@{ Wave = [int]$event.Wave; Ordinal = [int]$event.Ordinal }
                break
            }
        }
    }
    return $map
}
function Invoke-G0 {
    param($A, $B, $caseJson)
    $birthA = $A.BirthParsed
    $birthB = $B.BirthParsed
    $eventsA = Convert-EventTable $A.Events
    $created = Get-CaseWaveIds $eventsA
    $caseIds = New-Object System.Collections.Generic.HashSet[uint32]
    foreach ($idValue in $created.Keys) { $null = $caseIds.Add([uint32]$idValue) }
    $caseFilter = 'events'
    $waveCount = $null
    if ($null -ne $caseJson -and $null -ne $caseJson.PSObject.Properties['waveCount']) { $waveCount = [int]$caseJson.waveCount }
    # groups from send rows (group may carry non-case members; total is the seal total)
    $groups = [ordered]@{}
    foreach ($row in $birthA.Rows) {
        if ($row.Stage -ne 'send') { continue }
        $key = $row.GroupKey
        if (-not $groups.Contains($key)) {
            $groups[$key] = [pscustomobject]@{ Key = $key; Members = New-Object System.Collections.Generic.HashSet[uint32]; Total = 0; ChunkCounts = @{}; SendRows = 0; MinWave = 999; Waves = (New-Object System.Collections.Generic.List[int]); NonCase = (New-Object System.Collections.Generic.List[uint32]); CommitFrames = (New-Object System.Collections.Generic.List[int]) }
        }
        $group = $groups[$key]
        $null = $group.Members.Add($row.Id)
        $group.Total = $row.Total
        $group.SendRows++
        if (-not $group.ChunkCounts.ContainsKey($row.ChunkIndex)) { $group.ChunkCounts[$row.ChunkIndex] = 0 }
        $group.ChunkCounts[$row.ChunkIndex]++
    }
    $idToGroup = @{}
    foreach ($key in $groups.Keys) { foreach ($member in $groups[$key].Members) { $idToGroup[$member] = $key } }
    if ($created.Count -eq 0) {
        $caseFilter = 'send-total'
        Add-Uncovered 'G0' 'UNCOVERED(case-filter)' @{ reason = 'projectile-case-events.tsv missing; fell back to send total' }
    }
    # host-process destruction frames: destroyedAtBirth = native_destruction.frame - source_created.frame <= 2
    $destroyedAtBirth = New-Object System.Collections.Generic.HashSet[uint32]
    $destroyedFrames = @{}
    $createdFrames = @{}
    if ($null -ne $eventsA) {
        foreach ($idValue in $eventsA.Keys) {
            $createdRow = @($eventsA[$idValue] | Where-Object { $_.Stage -eq 'source_created' }) | Select-Object -First 1
            $destroyRow = @($eventsA[$idValue] | Where-Object { $_.Stage -eq 'native_destruction' }) | Select-Object -First 1
            if ($null -ne $createdRow) { $createdFrames[$idValue] = $createdRow.Frame }
            if ($null -ne $destroyRow) { $destroyedFrames[$idValue] = $destroyRow.Frame }
            if ($null -ne $createdRow -and $null -ne $destroyRow -and ($destroyRow.Frame - $createdRow.Frame) -le 2) {
                $null = $destroyedAtBirth.Add([uint32]$idValue)
            }
        }
    }
    # destroyedAtBirth is only credited when the client saw the id (snapshot/remove) and never prepared/committed it.
    $bEvents = Convert-EventTable $B.Events
    $bPreparedIds = New-Object System.Collections.Generic.HashSet[uint32]
    foreach ($row in $birthB.Rows) { if ($row.Stage -eq 'prepare') { $null = $bPreparedIds.Add([uint32]$row.Id) } }
    $bCommittedIds = New-Object System.Collections.Generic.HashSet[uint32]
    foreach ($row in $birthB.Rows) { if ($row.Stage -eq 'commit') { $null = $bCommittedIds.Add([uint32]$row.Id) } }
    $destroyedAtBirthConfirmed = New-Object System.Collections.Generic.HashSet[uint32]
    $destroyedUnconfirmed = New-Object System.Collections.Generic.List[uint32]
    foreach ($destroyedId in $destroyedAtBirth) {
        $seenOnClient = $false
        $sawSnapshot = $false
        $sawRemove = $false
        if ($bEvents.ContainsKey($destroyedId)) {
            foreach ($eventRow in $bEvents[$destroyedId]) {
                if ($eventRow.Stage -eq 'snapshot_received' -or $eventRow.Stage -eq 'replica_created') { $sawSnapshot = $true }
                if ($eventRow.Stage -eq 'remove_received' -or $eventRow.Stage -eq 'replica_expired') { $sawRemove = $true }
            }
        }
        $seenOnClient = ($sawSnapshot -and $sawRemove)
        if ($seenOnClient -and -not $bPreparedIds.Contains($destroyedId) -and -not $bCommittedIds.Contains($destroyedId)) {
            $null = $destroyedAtBirthConfirmed.Add($destroyedId)
        } else {
            $destroyedUnconfirmed.Add($destroyedId)
        }
    }
    # wave -> group mapping: every case id of the wave must live in exactly one group (extra non-case members allowed)
    $waves = @($created.Values | ForEach-Object { $_.Wave } | Sort-Object -Unique)
    $waveGroups = @{}
    $waveCaseIds = @{}
    foreach ($wave in $waves) {
        $ids = @($created.Keys | Where-Object { $created[$_].Wave -eq $wave } | ForEach-Object { [uint32]$_ })
        $waveCaseIds[$wave] = $ids
        $matched = @()
        foreach ($key in $groups.Keys) {
            $inside = 0
            foreach ($idValue in $ids) { if ($groups[$key].Members.Contains($idValue)) { $inside++ } }
            if ($inside -eq $ids.Count) { $matched += $key }
        }
        if ($matched.Count -ne 1) {
            Add-Uncovered 'G0' 'UNCOVERED(case-map)' @{ wave = $wave; waveIds = $ids.Count; matchedGroups = $matched }
        } else {
            $waveGroups[$wave] = $matched[0]
            $groups[$matched[0]].MinWave = [Math]::Min($groups[$matched[0]].MinWave, $wave)
        }
    }
    $caseGroupByKey = @{}
    $caseGroupList = New-Object System.Collections.Generic.List[object]
    foreach ($wave in ($waveGroups.Keys | Sort-Object)) {
        $key = $waveGroups[$wave]
        if (-not $caseGroupByKey.ContainsKey($key)) {
            $caseGroupByKey[$key] = $groups[$key]
            $caseGroupList.Add($groups[$key])
        }
        $caseGroupByKey[$key].Waves.Add([int]$wave)
        foreach ($member in $groups[$key].Members) {
            if (-not $caseIds.Contains($member) -and -not $groups[$key].NonCase.Contains($member)) { $groups[$key].NonCase.Add($member) }
        }
    }
    $nonCaseGroupKeys = @($groups.Keys | Where-Object { -not $caseGroupByKey.ContainsKey($_) })
    $nonCaseMembers = 0
    foreach ($key in $nonCaseGroupKeys) { $nonCaseMembers += $groups[$key].Members.Count }
    # commits by group member
    $commitRows = @($birthB.Rows | Where-Object { $_.Stage -eq 'commit' })
    $commitById = @{}
    $duplicateCommits = 0
    foreach ($row in $commitRows) {
        if ($commitById.ContainsKey($row.Id)) { $duplicateCommits++; continue }
        $commitById[$row.Id] = $row
        if ($idToGroup.ContainsKey($row.Id)) {
            $group = $groups[$idToGroup[$row.Id]]
            $group.CommitFrames.Add($row.Frame)
        }
    }
    $waveGroupRows = @($waveGroups.Keys | Sort-Object | ForEach-Object { [pscustomobject]@{ wave = $_; groupKey = $waveGroups[$_] } })
    $groupSummaries = New-Object System.Collections.Generic.List[object]
    $keyOrderOk = $true
    $previousKey = -1
    foreach ($group in $caseGroupList) {
        if ($group.Key -le $previousKey) { $keyOrderOk = $false }
        $previousKey = $group.Key
    }
    $countOk = $true
    $chunkOk = $true
    $memberAccountOk = $true
    $unaccountedIdsAll = New-Object System.Collections.Generic.List[uint32]
    $firstGroupBoundary = $false
    $destroyedReport = New-Object System.Collections.Generic.List[object]
    $script:GroupCaseAccounting = @{}
    foreach ($group in $caseGroupList) {
        $groupCaseIds = New-Object System.Collections.Generic.HashSet[uint32]
        foreach ($wave in $group.Waves) { foreach ($idValue in $waveCaseIds[$wave]) { $null = $groupCaseIds.Add($idValue) } }
        $committedMembers = @()
        foreach ($member in $group.Members) { if ($commitById.ContainsKey($member)) { $committedMembers += $member } }
        $committedCase = @($groupCaseIds | Where-Object { $commitById.ContainsKey($_) })
        $destroyedCase = @($groupCaseIds | Where-Object { $destroyedAtBirthConfirmed.Contains($_) -and -not $commitById.ContainsKey($_) })
        $missingCase = @($groupCaseIds | Where-Object { -not $commitById.Contains($_) -and -not $destroyedAtBirthConfirmed.Contains($_) })
        $committedNonCase = @($group.NonCase | Where-Object { $commitById.ContainsKey($_) })
        $unaccounted = @($group.Members | Where-Object { -not $commitById.Contains($_) -and -not $destroyedAtBirthConfirmed.Contains($_) })
        $caseUnion = New-Object System.Collections.Generic.HashSet[uint32]
        foreach ($member in $committedCase) { $null = $caseUnion.Add([uint32]$member) }
        foreach ($member in $destroyedCase) { $null = $caseUnion.Add([uint32]$member) }
        $caseMissing = @($groupCaseIds | Where-Object { -not $caseUnion.Contains($_) })
        $unionOk = ($caseMissing.Count -eq 0)
        if (-not $unionOk) {
            if ($group.NonCase.Count -gt 0 -and $committedCase.Count -eq 0) {
                $firstGroupBoundary = $true
            } else {
                $countOk = $false
                Add-DetailRow 'G0' 'group-missing-members' @{ groupKey = $group.Key; missing = $missingCase.Count; sample = @($missingCase | Select-Object -First 8) }
            }
        }
        $isBoundaryGroup = ($group.NonCase.Count -gt 0 -and $committedCase.Count -eq 0 -and $unaccounted.Count -gt 0)
        $script:GroupCaseAccounting[$group.Key] = [pscustomobject]@{ Expected = $groupCaseIds.Count; Committed = $committedCase.Count; Destroyed = $destroyedCase.Count; Boundary = $isBoundaryGroup; Missing = $missingCase.Count }
        if ($isBoundaryGroup) {
            $firstGroupBoundary = $true
            Add-Uncovered 'G0' 'UNCOVERED(first-group-boundary)' @{ groupKey = $group.Key; groupTotal = $group.Total; committedCase = $committedCase.Count; destroyedAtBirth = $destroyedCase.Count; unaccounted = $unaccounted.Count }
        } elseif ($unaccounted.Count -gt 0) {
            $memberAccountOk = $false
            foreach ($idValue in $unaccounted) { $unaccountedIdsAll.Add($idValue) }
        }
        # accounting identity: committed + destroyedAtBirth + unaccounted == groupTotal
        $identity = $committedMembers.Count + $destroyedCase.Count + $unaccounted.Count
        if ($identity -ne $group.Total) {
            $memberAccountOk = $false
            Add-DetailRow 'G0' 'group-accounting' @{ groupKey = $group.Key; groupTotal = $group.Total; committed = $committedMembers.Count; destroyedAtBirth = $destroyedCase.Count; unaccounted = $unaccounted.Count }
        }
        # chunk shape from the seal total (ceil(total/23))
        $expectedChunks = New-Object System.Collections.Generic.List[int]
        $remaining = $group.Total
        while ($remaining -gt 0) { $size = [Math]::Min(23, $remaining); $expectedChunks.Add($size); $remaining -= $size }
        $sizes = @($group.ChunkCounts.Keys | Sort-Object | ForEach-Object { $group.ChunkCounts[$_] })
        $shapeOk = ($sizes.Count -eq $expectedChunks.Count)
        if ($shapeOk) { for ($i = 0; $i -lt $sizes.Count; $i++) { if ($sizes[$i] -ne $expectedChunks[$i]) { $shapeOk = $false } } }
        if (-not $shapeOk) { $chunkOk = $false }
        foreach ($destroyedId in $destroyedCase) {
            $clientRecv = $null
            $clientRemove = $null
            if ($bEvents.ContainsKey($destroyedId)) {
                foreach ($eventRow in $bEvents[$destroyedId]) {
                    if (($eventRow.Stage -eq 'snapshot_received' -or $eventRow.Stage -eq 'replica_created') -and $null -eq $clientRecv) { $clientRecv = $eventRow.Frame }
                    if (($eventRow.Stage -eq 'remove_received' -or $eventRow.Stage -eq 'replica_expired') -and $null -eq $clientRemove) { $clientRemove = $eventRow.Frame }
                }
            }
            $destroyedReport.Add([pscustomobject]@{ id = $destroyedId; created = $createdFrames[$destroyedId]; destroyed = $destroyedFrames[$destroyedId]; delta = ($destroyedFrames[$destroyedId] - $createdFrames[$destroyedId]); clientRecv = $clientRecv; clientRemove = $clientRemove; clientPrepared = $bPreparedIds.Contains($destroyedId); clientCommitted = $bCommittedIds.Contains($destroyedId); terminal = 'seen-not-committed' })
        }
        $commitFrames = @($group.CommitFrames | Sort-Object -Unique)
        $groupSummaries.Add([pscustomobject]@{
            key = $group.Key; waves = @($group.Waves); expected = $groupCaseIds.Count; total = $group.Total
            caseIds = $groupCaseIds.Count; committedAll = $committedMembers.Count
            committedCase = $committedCase.Count; committedNonCase = $committedNonCase.Count
            destroyedAtBirth = $destroyedCase.Count; unaccounted = $unaccounted.Count
            nonCaseGrouped = @($group.NonCase); commitFrames = $commitFrames; chunks = $sizes
            sealTotalSource = 'UNCOVERED(seal-total-not-observed)'
        })
    }
    Add-Summary 'G0' 'groups' @{ caseFilter = $caseFilter; caseGroups = $caseGroupList.Count; nonCaseGroups = $nonCaseGroupKeys.Count; nonCaseMembers = $nonCaseMembers; waveCount = $waveCount; waveGroups = $waveGroupRows }
    Add-DetailRow 'G0' 'group-details' $groupSummaries
    if ($caseGroupList.Count -eq 0) {
        Add-Uncovered 'G0' 'UNCOVERED_NO_CASE_GROUP' @{ created = $created.Count; groups = $groups.Count }
        $script:Created = $created
        $script:CaseGroups = @()
        $script:IdToGroup = $idToGroup
        $script:GroupCenters = @{}
        return
    }
    if ($null -eq $waveCount) {
        Add-Uncovered 'G0' 'UNCOVERED(wave-count-missing)' @{ reason = 'projectile-case.json waveCount missing' }
    } else {
        Add-Check 'G0' 'wave-count' ($caseGroupList.Count -eq $waveCount) @{ expected = $waveCount; actual = $caseGroupList.Count }
    }
    Add-Check 'G0' 'group-key-order' $keyOrderOk @{ keys = @($caseGroupList | ForEach-Object { $_.Key }) }
    Add-Check 'G0' 'group-member-accounting' $memberAccountOk @{ unaccounted = $unaccountedIdsAll.Count; sample = @($unaccountedIdsAll | Select-Object -First 8) }
    if (-not $memberAccountOk) { Add-Uncovered 'G0' 'UNCOVERED(group-member-unaccounted)' @{ unaccounted = $unaccountedIdsAll.Count; sample = @($unaccountedIdsAll | Select-Object -First 8) } }
    Add-Check 'G0' 'group-complete' $countOk @{ expectedPerGroup = $script:Ctx.Count; caseGroups = $caseGroupList.Count; firstGroupBoundary = $firstGroupBoundary }
    if (-not $countOk) { Add-Fail 'G0' 'FAIL_GROUP_INCOMPLETE' }
    # same-frame commit per group (only when the group has commits)
    $framesOk = $true
    foreach ($group in $caseGroupList) { if ($group.CommitFrames.Count -gt 0 -and @($group.CommitFrames | Sort-Object -Unique).Count -ne 1) { $framesOk = $false } }
    Add-Check 'G0' 'same-frame-commit' $framesOk @{ groups = $caseGroupList.Count }
    if (-not $framesOk) { Add-Fail 'G0' 'FAIL_FIRST_VISIBLE_SPLIT' }
    Add-Check 'G0' 'chunk-shape' $chunkOk @{ note = 'expected chunks from seal total ceil(total/23)' }
    if (-not $chunkOk) { Add-Fail 'G0' 'FAIL_CHUNK_SHAPE' }
    Add-Check 'G0' 'duplicate-commit' ($duplicateCommits -eq 0) @{ duplicateIds = $duplicateCommits }
    if ($duplicateCommits -gt 0) { Add-Fail 'G0' 'FAIL_DUPLICATE_COMMIT' }
    # commit frames non-decreasing across wave order
    $commitFramesPerGroup = @{}
    $nonDecreasing = $true
    $previousFrame = -1
    foreach ($group in ($caseGroupList | Sort-Object MinWave)) {
        if ($group.CommitFrames.Count -eq 0) { continue }
        $frame = ($group.CommitFrames | Measure-Object -Minimum).Minimum
        if ($frame -lt $previousFrame) { $nonDecreasing = $false }
        $previousFrame = $frame
        $commitFramesPerGroup[$group.Key] = $frame
    }
    $frameRows = @($commitFramesPerGroup.Keys | Sort-Object | ForEach-Object { [pscustomobject]@{ groupKey = $_; frame = $commitFramesPerGroup[$_] } })
    Add-Check 'G0' 'commit-order' $nonDecreasing @{ frames = $frameRows }
    if (-not $nonDecreasing) { Add-Fail 'G0' 'FAIL_FIRST_VISIBLE_SPLIT' }
    Add-Evidence 'G0' 'destroyed-at-birth' @{ ids = @($destroyedAtBirthConfirmed | Sort-Object); unconfirmed = @($destroyedUnconfirmed | Sort-Object); details = $destroyedReport }
    if (-not ($null -ne $caseJson -and $null -ne $caseJson.PSObject.Properties['selfTestSynthetic'])) {
        Add-Uncovered 'G0' 'UNCOVERED(seal-total-not-observed)' @{ reason = 'trace has no seal stage; counters expose seal counts only; send-row total is not a seal total'; perGroupSource = 'sealTotalSource in group-details' }
    }
    # G0-e seals from counters (counts only; total member accounting is above)
    $countersB = $B.Counters
    if ($null -eq $countersB -or $countersB.Rows.Count -eq 0) {
        Add-Uncovered 'G0' 'UNCOVERED(counters-missing)' @{}
    } else {
        $last = $countersB.Rows[$countersB.Rows.Count - 1]
        $map = Parse-Counters (Get-PropertyValue $last 'counters')
        $unsealed = ConvertTo-Number $map['unsealed']
        $sealsRecv = ConvertTo-Number $map['sealsRecv']
        $ledgerSeals = ConvertTo-Number $map['ledgerSeals']
        $boundaryGroups = @($caseGroupList | Where-Object { $_.NonCase.Count -gt 0 -and $_.CommitFrames.Count -eq 0 }).Count
        $ok = ($unsealed -eq 0) -and ($sealsRecv -gt 0) -and ($ledgerSeals -ge ($caseGroupList.Count - $boundaryGroups))
        Add-Check 'G0' 'seals-received' $ok @{ unsealed = $unsealed; sealsRecv = $sealsRecv; ledgerSeals = $ledgerSeals; caseGroups = $caseGroupList.Count; boundaryGroups = $boundaryGroups }
    }
    $script:Created = $created
    $script:CaseGroups = $caseGroupList
    $script:IdToGroup = $idToGroup
    $script:GroupCenters = @{}
    $committedCaseTotal = 0
    foreach ($key in $script:GroupCaseAccounting.Keys) { $committedCaseTotal += $script:GroupCaseAccounting[$key].Committed }
    $script:ExpectedCommittedMembers = $committedCaseTotal
    $script:BoundaryGroups = @($caseGroupList | Where-Object { $_.NonCase.Count -gt 0 -and $_.CommitFrames.Count -eq 0 }).Count
}
function Add-DetailRow {
    param([string]$axis, [string]$name, $measured)
    $script:Ctx.Details.Add([pscustomobject]@{ axis = $axis; check = $name; ok = $true; kind = 'row'; measured = $measured })
}
function Add-Fail {
    param([string]$axis, [string]$code)
    if (-not $script:Ctx.Fails[$axis].Contains($code)) { $script:Ctx.Fails[$axis] += $code }
}

function Get-OrdinalMap {
    if ($null -ne $script:Created -and $script:Created.Count -gt 0) {
        $map = @{}
        foreach ($key in $script:Created.Keys) { $map[$key] = [int]$script:Created[$key].Ordinal }
        return $map
    }
    return $null
}
function Invoke-G1 {
    param($A, $B)
    $birthB = $B.BirthParsed
    $birthA = $A.BirthParsed
    if ($null -eq $birthB -or -not $birthB.HasLive) {
        Add-Uncovered 'G1' 'UNCOVERED(live-columns-missing)' @{ reason = 'birth-group.csv lacks drainFrame/sameFrame/live* columns' }
        return
    }
    if ($null -eq $birthA -or -not $birthA.HasLive) {
        Add-Uncovered 'G1' 'UNCOVERED(host-live-columns-missing)' @{ reason = 'host birth-group.csv lacks live columns; host baseline unobtainable' }
    }
    $ordinalMap = Get-OrdinalMap
    $commitById = @{}
    foreach ($row in $birthB.Rows) { if ($row.Stage -eq 'commit') { if (-not $commitById.ContainsKey($row.Id)) { $commitById[$row.Id] = New-Object System.Collections.Generic.List[object] }; $commitById[$row.Id].Add($row) } }
    $hostCaptureById = @{}
    if ($null -ne $birthA) {
        foreach ($row in $birthA.Rows) { if ($row.Stage -eq 'capture') { if (-not $hostCaptureById.ContainsKey($row.Id)) { $hostCaptureById[$row.Id] = $row } } }
    }
    $radiusDeviations = New-Object System.Collections.Generic.List[double]
    $spacingDeviations = New-Object System.Collections.Generic.List[double]
    $angleDeviations = New-Object System.Collections.Generic.List[double]
    $hostDeltas = New-Object System.Collections.Generic.List[double]
    $sameFrameMisses = 0
    $liveSourceMisses = 0
    $hostDelayMembers = 0
    $hostMissingMembers = 0
    $displayTimeSpreadMax = 0.0
    $displayTimeSamples = 0
    $groupSummaries = New-Object System.Collections.Generic.List[object]
    foreach ($group in $script:CaseGroups) {
        $positions = New-Object System.Collections.Generic.List[object]
        $spreadValues = New-Object System.Collections.Generic.List[double]
        foreach ($member in $group.Members) {
            if (-not $script:Created.ContainsKey([uint32]$member)) { continue }
            if (-not $commitById.ContainsKey($member)) { continue }
            $row = $commitById[$member][0]
            $ordinal = if ($null -ne $ordinalMap -and $ordinalMap.ContainsKey($member)) { $ordinalMap[$member] } else { $row.Ordinal }
            if ($null -eq $row.LivePosSource) { $liveSourceMisses++; continue }
            if ([int]$row.LivePosSource -ne 0) { $liveSourceMisses++; continue }
            if ($null -eq $row.SameFrame -or [int]$row.SameFrame -ne 1) { $sameFrameMisses++ }
            if ($null -ne $row.DisplayTime) { $spreadValues.Add([double]$row.DisplayTime); $displayTimeSamples++ }
            $positions.Add([pscustomobject]@{ Id = $member; Ordinal = [int]$ordinal; X = [double]$row.LiveX; Y = [double]$row.LiveY; Row = $row; Host = $null })
        }
        $positions = @($positions | Sort-Object Ordinal)
        if ($positions.Count -lt 3) {
            if ($group.CommitFrames.Count -eq 0) {
                Add-Evidence 'G1' 'skipped-group' @{ key = $group.Key; reason = 'no client commit rows (first-group boundary or unsealed)' }
            } else {
                Add-Uncovered 'G1' 'UNCOVERED(client-commit-missing)' @{ key = $group.Key; members = $positions.Count }
            }
            continue
        }
        if ($Case -eq 'enemy-ring') {
        $xs = [double[]]@($positions | ForEach-Object { $_.X })
        $ys = [double[]]@($positions | ForEach-Object { $_.Y })
        $fit = Fit-Circle $xs $ys
        if ($null -eq $fit) {
            Add-Uncovered 'G1' 'UNCOVERED(circle-fit)' @{ key = $group.Key }
            continue
        }
        $script:GroupCenters[$group.Key] = @($fit.cx, $fit.cy)
        $radius = $script:Thresholds.radius
        $radii = New-Object System.Collections.Generic.List[double]
        foreach ($point in $positions) {
            $dx = $point.X - $fit.cx; $dy = $point.Y - $fit.cy
            $r = [Math]::Sqrt($dx * $dx + $dy * $dy)
            $radii.Add($r)
            $radiusDeviations.Add([Math]::Abs($r - $radius))
        }
        $maxRadius = ($radii | Measure-Object -Maximum).Maximum
        $minRadius = ($radii | Measure-Object -Minimum).Minimum
        if ($null -ne $ordinalMap) {
            $angles = @{}
            foreach ($point in $positions) {
                $angles[$point.Ordinal] = [Math]::Atan2($point.Y - $fit.cy, $point.X - $fit.cx)
            }
            $expectedSpacing = 2.0 * [Math]::PI / $script:Ctx.Count
            for ($i = 0; $i -lt $positions.Count; $i++) {
                $current = $positions[$i]
                $next = $positions[($i + 1) % $positions.Count]
                # adjacent in the authored ring only; skip the pair spanning a destroyedAtBirth/missing member
                $ordinalGap = ($next.Ordinal - $current.Ordinal + $script:Ctx.Count) % $script:Ctx.Count
                if ($ordinalGap -ne 1) { continue }
                $dx = $next.X - $current.X; $dy = $next.Y - $current.Y
                $chord = [Math]::Sqrt($dx * $dx + $dy * $dy)
                $spacingDeviations.Add([Math]::Abs($chord - 2.0 * $radius * [Math]::Sin([Math]::PI / $script:Ctx.Count)))
                $delta = Wrap-Angle ($angles[$next.Ordinal] - $angles[$current.Ordinal])
                if ($delta -lt 0) { $delta += 2.0 * [Math]::PI }
                $angleDeviations.Add([Math]::Abs($delta - $expectedSpacing) * 180.0 / [Math]::PI)
            }
        }
        }
        if ($spreadValues.Count -gt 1) {
            $spread = ($spreadValues | Measure-Object -Maximum).Maximum - ($spreadValues | Measure-Object -Minimum).Minimum
            if ($spread -gt $displayTimeSpreadMax) { $displayTimeSpreadMax = $spread }
        }
        # host baseline
        $hostByOrdinal = @{}
        if ($Case -eq 'enemy-ring') {
        if ($hostCaptureById.Count -gt 0) {
            foreach ($point in $positions) {
                if (-not $hostCaptureById.ContainsKey($point.Id)) { continue }
                $hostRow = $hostCaptureById[$point.Id]
                if ($null -eq $hostRow.LiveX -or $null -eq $hostRow.LiveY) { continue }
                if ($null -ne $hostRow.LivePosSource -and [int]$hostRow.LivePosSource -ne 0) { continue }
                $frameDiff = if ($null -ne $hostRow.SameFrame -and [int]$hostRow.SameFrame -eq 1) { 0 } elseif ($null -ne $hostRow.DrainFrame) { [double]$hostRow.DrainFrame - [double]$hostRow.Frame } else { 0 }
                if ($frameDiff -gt $script:Thresholds.hostDelayFrames) { $hostDelayMembers++; continue }
                $hostByOrdinal[$point.Ordinal] = [pscustomobject]@{ X = [double]$hostRow.LiveX; Y = [double]$hostRow.LiveY; FrameDiff = $frameDiff }
            }
        }
        $missingHost = 0
        foreach ($point in $positions) { if (-not $hostByOrdinal.ContainsKey($point.Ordinal)) { $missingHost++ } }
        $hostMissingMembers += $missingHost
        if ($hostByOrdinal.Count -ge 3) {
            $hxs = [double[]]@($hostByOrdinal.Values | ForEach-Object { $_.X })
            $hys = [double[]]@($hostByOrdinal.Values | ForEach-Object { $_.Y })
            $hostFit = Fit-Circle $hxs $hys
            if ($null -ne $hostFit) {
                foreach ($point in $positions) {
                    if (-not $hostByOrdinal.ContainsKey($point.Ordinal)) { continue }
                    $hostRowPoint = $hostByOrdinal[$point.Ordinal]
                    $clientRadius = [Math]::Sqrt(($point.X - $fit.cx) * ($point.X - $fit.cx) + ($point.Y - $fit.cy) * ($point.Y - $fit.cy))
                    $hostRadius = [Math]::Sqrt(($hostRowPoint.X - $hostFit.cx) * ($hostRowPoint.X - $hostFit.cx) + ($hostRowPoint.Y - $hostFit.cy) * ($hostRowPoint.Y - $hostFit.cy))
                    $hostDeltas.Add([Math]::Abs($clientRadius - $hostRadius))
                }
            }
        }
        }
        if ($Case -eq 'enemy-ring') {
            $groupSummaries.Add([pscustomobject]@{
                key = $group.Key; members = $positions.Count; fitCenter = @($fit.cx, $fit.cy)
                radiusMaxDeviation = ($radiusDeviations | Measure-Object -Maximum).Maximum
                radiusSpread = $maxRadius - $minRadius
                radiusP50 = Get-Percentile $radii.ToArray() 0.5
                radiusP95 = Get-Percentile $radii.ToArray() 0.95
                hostSamples = $hostByOrdinal.Count
            })
        } else {
            $groupSummaries.Add([pscustomobject]@{ key = $group.Key; members = $positions.Count; fitCenter = $null })
        }
    }
    $radiusArray = $radiusDeviations.ToArray()
    $spacingArray = $spacingDeviations.ToArray()
    $angleArray = $angleDeviations.ToArray()
    $hostArray = $hostDeltas.ToArray()
    $radiusMax = if ($radiusArray.Length -gt 0) { ($radiusArray | Measure-Object -Maximum).Maximum } else { $null }
    $spacingMax = if ($spacingArray.Length -gt 0) { ($spacingArray | Measure-Object -Maximum).Maximum } else { $null }
    $angleMax = if ($angleArray.Length -gt 0) { ($angleArray | Measure-Object -Maximum).Maximum } else { $null }
    $hostMax = if ($hostArray.Length -gt 0) { ($hostArray | Measure-Object -Maximum).Maximum } else { $null }
    if ($Case -eq 'enemy-ring' -and $radiusArray.Length -eq 0) {
        Add-Uncovered 'G1' 'UNCOVERED(no-geometry-samples)' @{ reason = 'no case commit row carried a live transform position' }
        return
    }
    if ($Case -eq 'enemy-ring') {
        $radiusOk = ($null -ne $radiusMax -and $radiusMax -le $script:Thresholds.radiusTolerance)
        Add-Check 'G1' 'radius' $radiusOk @{ maxDeviation = $radiusMax; p50 = (Get-Percentile $radiusArray 0.5); p95 = (Get-Percentile $radiusArray 0.95); tolerance = $script:Thresholds.radiusTolerance; sensitivity = $script:Thresholds.radiusSensitivity }
        if (-not $radiusOk) { Add-Fail 'G1' 'FAIL_GEOMETRY_RADIUS' }
        $spacingOk = ($null -ne $spacingMax -and $spacingMax -le $script:Thresholds.spacingTolerance)
        Add-Check 'G1' 'spacing' $spacingOk @{ maxDeviation = $spacingMax; p50 = (Get-Percentile $spacingArray 0.5); p95 = (Get-Percentile $spacingArray 0.95); tolerance = $script:Thresholds.spacingTolerance }
        if (-not $spacingOk) { Add-Fail 'G1' 'FAIL_GEOMETRY_SPACING' }
        $angleOk = ($null -ne $angleMax -and $angleMax -le $script:Thresholds.angleToleranceDeg)
        Add-Check 'G1' 'angle' $angleOk @{ maxDeviationDeg = $angleMax; toleranceDeg = $script:Thresholds.angleToleranceDeg }
        if (-not $angleOk) { Add-Fail 'G1' 'FAIL_GEOMETRY_ANGLE' }
    } else {
        Add-Evidence 'G1' 'radius-angle-undefined' @{ reason = 'birth-group-wave: radius/angle have no ring definition; centroid-relative geometry used' }
        $relativeResiduals = New-Object System.Collections.Generic.List[double]
        $relativeSpacing = New-Object System.Collections.Generic.List[double]
        foreach ($group in $script:CaseGroups) {
            $clientPoints = New-Object System.Collections.Generic.List[object]
            foreach ($row in $birthB.Rows) { if ($row.Stage -eq 'commit' -and $group.Members.Contains($row.Id) -and $null -ne $row.LivePosSource -and [int]$row.LivePosSource -eq 0) { $clientPoints.Add($row) } }
            $hostPoints = New-Object System.Collections.Generic.List[object]
            foreach ($row in $birthA.Rows) { if ($row.Stage -eq 'capture' -and $group.Members.Contains($row.Id) -and $null -ne $row.LiveX -and $null -ne $row.LiveY) { $hostPoints.Add($row) } }
            if ($clientPoints.Count -lt 3 -or $hostPoints.Count -lt 3) { continue }
            $clientCx = ($clientPoints | ForEach-Object { $_.LiveX } | Measure-Object -Average).Average
            $clientCy = ($clientPoints | ForEach-Object { $_.LiveY } | Measure-Object -Average).Average
            $hostCx = ($hostPoints | ForEach-Object { $_.LiveX } | Measure-Object -Average).Average
            $hostCy = ($hostPoints | ForEach-Object { $_.LiveY } | Measure-Object -Average).Average
            $hostById = @{}
            foreach ($row in $hostPoints) { $hostById[$row.Id] = $row }
            foreach ($row in $clientPoints) {
                if (-not $hostById.ContainsKey($row.Id)) { continue }
                $hostRow = $hostById[$row.Id]
                $dx = ($row.LiveX - $clientCx) - ($hostRow.LiveX - $hostCx)
                $dy = ($row.LiveY - $clientCy) - ($hostRow.LiveY - $hostCy)
                $relativeResiduals.Add([Math]::Sqrt($dx * $dx + $dy * $dy))
            }
        }
        $residualArray = $relativeResiduals.ToArray()
        if ($residualArray.Length -eq 0) {
            Add-Uncovered 'G1' 'UNCOVERED(no-geometry-samples)' @{ reason = 'birth-group-wave: no paired client/host positions' }
            return
        }
        $residualMax = if ($residualArray.Length -gt 0) { ($residualArray | Measure-Object -Maximum).Maximum } else { $null }
        $residualP95 = Get-Percentile $residualArray 0.95
        $relativeOk = ($null -ne $residualMax -and $residualMax -le $script:Thresholds.waveCentroidRelativeMax -and $residualP95 -le $script:Thresholds.waveCentroidRelativeP95)
        Add-Check 'G1' 'centroid-relative' $relativeOk @{ max = $residualMax; p95 = $residualP95; maxTolerance = $script:Thresholds.waveCentroidRelativeMax; p95Tolerance = $script:Thresholds.waveCentroidRelativeP95 }
        if (-not $relativeOk) { Add-Fail 'G1' 'FAIL_GEOMETRY_CENTROID' }
    }
    if ($Case -eq 'enemy-ring') {
        if ($hostArray.Length -gt 0) {
            $hostOk = ($hostMax -le $script:Thresholds.hostDeltaTolerance)
            Add-Check 'G1' 'host-delta' $hostOk @{ max = $hostMax; p50 = (Get-Percentile $hostArray 0.5); p95 = (Get-Percentile $hostArray 0.95); tolerance = $script:Thresholds.hostDeltaTolerance; samples = $hostArray.Length; hostDelayMembers = $hostDelayMembers; hostMissingMembers = $hostMissingMembers }
            if (-not $hostOk) { Add-Fail 'G1' 'FAIL_GEOMETRY_HOST_DELTA' }
        } else {
            Add-Uncovered 'G1' 'UNCOVERED(host-baseline-missing)' @{ hostDelayMembers = $hostDelayMembers; hostMissingMembers = $hostMissingMembers }
        }
    }
    if ($sameFrameMisses -gt 0) { Add-Uncovered 'G1' 'UNCOVERED(client-commit-not-same-frame)' @{ members = $sameFrameMisses } }
    if ($liveSourceMisses -gt 0) { Add-Uncovered 'G1' 'UNCOVERED(client-live-missing)' @{ members = $liveSourceMisses } }
    if ($displayTimeSpreadMax -gt 0) {
        Add-Uncovered 'G1' 'UNCOVERED(displayTimeSpread)' @{ spread = $displayTimeSpreadMax; samples = $displayTimeSamples; limit = $script:Thresholds.displayTimeSpreadLimit }
    } else {
        Add-Evidence 'G1' 'displayTimeSpread' @{ spread = 0.0; samples = $displayTimeSamples }
    }
    Add-Summary 'G1' 'groups' $groupSummaries
    Add-Summary 'G1' 'host' @{ hostDelayMembers = $hostDelayMembers; hostMissingMembers = $hostMissingMembers; hostSamples = $hostArray.Length }
}

function Invoke-G2 {
    param($A, $B)
    $stallB = $B.StallParsed
    $stallA = $A.StallParsed
    if ($null -eq $stallB -or $stallB.Count -eq 0) {
        Add-Uncovered 'G2' 'UNCOVERED(stall-probe-unavailable)' @{ reason = 'client stall-probe.csv missing or empty' }
        return
    }
    $commitById = @{}
    foreach ($row in $B.BirthParsed.Rows) { if ($row.Stage -eq 'commit') { if (-not $commitById.ContainsKey($row.Id)) { $commitById[$row.Id] = $row } } }
    $eventsB = Convert-EventTable $B.Events
    $eventsA = Convert-EventTable $A.Events
    $coverageValues = New-Object System.Collections.Generic.List[double]
    $clientSteps = New-Object System.Collections.Generic.List[double]
    $hostSteps = New-Object System.Collections.Generic.List[double]
    $idClientSteps = New-Object System.Collections.Generic.List[double]
    $normalizedClient = New-Object System.Collections.Generic.List[double]
    $normalizedHost = New-Object System.Collections.Generic.List[double]
    $teleportFrames = 0
    $radiusViolations = 0
    $reversalClient = 0
    $reversalHost = 0
    $reversalComparable = $true
    $membersJudged = 0
    $memberUncovered = 0
    $hostBaselineMembers = 0
    $hostBaselineMissing = 0
    $stallSecondsMissing = $true
    foreach ($rows in $stallB.Values) { if ($rows.Count -gt 0 -and $null -ne $rows[0].Seconds) { $stallSecondsMissing = $false; break } }
    if ($stallSecondsMissing) { Add-Uncovered 'G2' 'UNCOVERED(stall-seconds-missing)' @{ reason = 'stall-probe.csv lacks seconds column; fell back to frame/60 wall time' } }
    $hostSecondsMissing = $true
    if ($null -ne $stallA) { foreach ($rows in $stallA.Values) { if ($rows.Count -gt 0 -and $null -ne $rows[0].Seconds) { $hostSecondsMissing = $false; break } } }
    $commitPreStepMissing = 0
    $commitJumpFrames = 0
    $commitStepDetails = New-Object System.Collections.Generic.List[object]
    $cadenceIds = New-Object System.Collections.Generic.HashSet[uint32]
    $cadenceFrames = New-Object System.Collections.Generic.List[int]
    $cadenceChords = New-Object System.Collections.Generic.List[double]
    $cadenceDts = New-Object System.Collections.Generic.List[double]
    $frameHitchCatchup = 0
    $clientDts = New-Object System.Collections.Generic.List[double]
    $idClientDts = New-Object System.Collections.Generic.List[double]
    $idClientFrames = New-Object System.Collections.Generic.List[int]
    $idClientPrevFrames = New-Object System.Collections.Generic.List[int]
    $clientStepMeta = New-Object System.Collections.Generic.List[object]
    foreach ($idValue in @($stallB.Keys)) {
        $commitRow = $null
        if ($commitById.ContainsKey($idValue)) { $commitRow = $commitById[$idValue] }
        if ($null -eq $commitRow) { continue }
        if (-not $script:Created.ContainsKey($idValue)) { continue }
        $commitFrame = $commitRow.Frame
        $vanishFrame = $null
        $vanishSource = 'stall'
        if ($null -ne $eventsB -and $eventsB.ContainsKey($idValue)) {
            $candidates = @($eventsB[$idValue] | Where-Object { ($_.Stage -eq 'remove_received' -or $_.Stage -eq 'replica_expired') -and $_.Frame -ge $commitFrame })
            if ($candidates.Count -gt 0) { $vanishFrame = ($candidates | ForEach-Object { $_.Frame } | Measure-Object -Minimum).Minimum; $vanishSource = 'events' }
        }
        $rows = @($stallB[$idValue] | Where-Object { $_.InRemote -eq 1 -and $_.Frame -ge $commitFrame })
        if ($null -eq $vanishFrame) {
            if ($rows.Count -gt 0) { $vanishFrame = ($rows | ForEach-Object { $_.Frame } | Measure-Object -Maximum).Maximum } else { $memberUncovered++; continue }
        }
        $rows = @($rows | Where-Object { $_.Frame -le $vanishFrame } | Sort-Object Frame)
        $denominator = [double]($vanishFrame - $commitFrame + 1)
        $coverage = if ($denominator -gt 0) { $rows.Count / $denominator } else { 0.0 }
        $coverageValues.Add($coverage)
        if ($coverage -lt $script:Thresholds.stallCoverageMinimum) {
            $memberUncovered++
            continue
        }
        $membersJudged++
        $idClientSteps = New-Object System.Collections.Generic.List[double]
        $idClientNormalized = New-Object System.Collections.Generic.List[double]
        $idClientDts = New-Object System.Collections.Generic.List[double]
        $idClientFrames = New-Object System.Collections.Generic.List[int]
        $idClientPrevFrames = New-Object System.Collections.Generic.List[int]
        $groupKey = if ($script:IdToGroup.ContainsKey($idValue)) { $script:IdToGroup[$idValue] } else { $null }
        $center = if ($null -ne $groupKey -and $script:GroupCenters.ContainsKey($groupKey)) { $script:GroupCenters[$groupKey] } else { $null }
        # client steps: wall time from stall-probe seconds (frame/60 only as fallback)
        $clientAngles = New-Object System.Collections.Generic.List[double]
        for ($i = 1; $i -lt $rows.Count; $i++) {
            $previous = $rows[$i - 1]; $current = $rows[$i]
            $dt = if ($null -ne $current.Seconds -and $null -ne $previous.Seconds -and [double]$current.Seconds -gt [double]$previous.Seconds) { [double]$current.Seconds - [double]$previous.Seconds } else { ($current.Frame - $previous.Frame) / 60.0 }
            if ($dt -le 0) { continue }
            $dx = $current.X - $previous.X; $dy = $current.Y - $previous.Y
            $step = [Math]::Sqrt($dx * $dx + $dy * $dy)
            $clientSteps.Add($step)
            $idClientSteps.Add($step)
            $idClientDts.Add($dt)
            $idClientFrames.Add([int]$current.Frame)
            $idClientPrevFrames.Add([int]$previous.Frame)
            $normalizedClient.Add($step / $dt)
            $idClientNormalized.Add($step / $dt)
        }
        if ($null -ne $center) {
            foreach ($row in $rows) { $clientAngles.Add([Math]::Atan2($row.Y - $center[1], $row.X - $center[0])) }
        } else {
            for ($i = 1; $i -lt $rows.Count; $i++) {
                $dx = $rows[$i].X - $rows[$i - 1].X; $dy = $rows[$i].Y - $rows[$i - 1].Y
                if ($dx -eq 0 -and $dy -eq 0) { continue }
                $clientAngles.Add([Math]::Atan2($dy, $dx))
            }
        }
        # host baseline: all InHost==1 rows of this id in the host's own frame range (peer clocks differ).
        $hostRows = @()
        if ($null -ne $stallA -and $stallA.ContainsKey($idValue)) {
            $hostRows = @($stallA[$idValue] | Where-Object { $_.InHost -eq 1 } | Sort-Object Frame)
        }
        $hostMaxStep = 0.0
        $hostMaxNormalized = 0.0
        for ($i = 1; $i -lt $hostRows.Count; $i++) {
            $previous = $hostRows[$i - 1]; $current = $hostRows[$i]
            $dt = if ($null -ne $current.Seconds -and $null -ne $previous.Seconds -and [double]$current.Seconds -gt [double]$previous.Seconds) { [double]$current.Seconds - [double]$previous.Seconds } else { ($current.Frame - $previous.Frame) / 60.0 }
            if ($dt -le 0) { continue }
            $dx = $current.X - $previous.X; $dy = $current.Y - $previous.Y
            $step = [Math]::Sqrt($dx * $dx + $dy * $dy)
            if ($step -gt $hostMaxStep) { $hostMaxStep = $step }
            $normalizedStep = $step / $dt
            if ($normalizedStep -gt $hostMaxNormalized) { $hostMaxNormalized = $normalizedStep }
            $hostSteps.Add($step)
            $normalizedHost.Add($normalizedStep)
        }
        if ($hostRows.Count -ge 2) { $hostBaselineMembers++ } else { $hostBaselineMissing++ }
        # per-step records used by G2-a (commit steps) and G2-b (cadence/hitch)
        for ($i = 0; $i -lt $idClientSteps.Count; $i++) {
            $clientStepMeta.Add([pscustomobject]@{ Id = $idValue; CommitFrame = $commitFrame; Frame = $idClientFrames[$i]; PrevFrame = $idClientPrevFrames[$i]; Step = $idClientSteps[$i]; Dt = $idClientDts[$i]; Norm = $idClientNormalized[$i]; HostMaxNorm = $hostMaxNormalized })
        }
        # G2-a: commit step before/after; no pre-commit visible position only counts commitPreStepMissing.
        $preNorm = $null
        $postNorm = $null
        foreach ($meta in $clientStepMeta) {
            if ($meta.Id -ne $idValue) { continue }
            if ($meta.Frame -eq $commitFrame) { $preNorm = $meta.Norm }
            if ($meta.PrevFrame -eq $commitFrame) { $postNorm = $meta.Norm }
        }
        if ($null -eq $preNorm) { $commitPreStepMissing++ }
        $commitNorm = $null
        if ($null -ne $preNorm -and $null -ne $postNorm) { $commitNorm = [Math]::Max($preNorm, $postNorm) } elseif ($null -ne $postNorm) { $commitNorm = $postNorm } elseif ($null -ne $preNorm) { $commitNorm = $preNorm }
        $commitStepDetails.Add([pscustomobject]@{ id = $idValue; commitFrame = $commitFrame; commitStepBefore = $preNorm; commitStepAfter = $postNorm; normSpeed = $commitNorm; hostMaxNorm = $hostMaxNormalized; hostRows = $hostRows.Count })
        # reversal counts relative to host, angles about the fitted ring center (not the world origin)
        $hostAngles = New-Object System.Collections.Generic.List[double]
        if ($null -ne $center) {
            foreach ($row in $hostRows) { $hostAngles.Add([Math]::Atan2($row.Y - $center[1], $row.X - $center[0])) }
        } else {
            for ($i = 1; $i -lt $hostRows.Count; $i++) {
                $dx = $hostRows[$i].X - $hostRows[$i - 1].X; $dy = $hostRows[$i].Y - $hostRows[$i - 1].Y
                if ($dx -eq 0 -and $dy -eq 0) { continue }
                $hostAngles.Add([Math]::Atan2($dy, $dx))
            }
        }
        $reversalClient += (Count-Reversals $clientAngles)
        $reversalHost += (Count-Reversals $hostAngles)
        if ($hostRows.Count -lt 3 -or $rows.Count -lt 3) { $reversalComparable = $false }
        # per-frame radius (shape invariant)
        $fit = Fit-Circle ([double[]]@($rows | ForEach-Object { $_.X })) ([double[]]@($rows | ForEach-Object { $_.Y }))
        if ($null -ne $fit) {
            foreach ($row in $rows) {
                $dx = $row.X - $fit.cx; $dy = $row.Y - $fit.cy
                $r = [Math]::Sqrt($dx * $dx + $dy * $dy)
                if ([Math]::Abs($r - $script:Thresholds.radius) -gt $script:Thresholds.radiusTolerance) { $radiusViolations++ }
            }
        }
    }
    $coverageArray = $coverageValues.ToArray()
    $clientStepArray = $clientSteps.ToArray()
    $normalizedClientArray = $normalizedClient.ToArray()
    $normalizedHostArray = $normalizedHost.ToArray()
    Add-Summary 'G2' 'coverage' @{ members = $script:Created.Count; judged = $membersJudged; uncovered = $memberUncovered; p50 = (Get-Percentile $coverageArray 0.5); min = (Get-Percentile $coverageArray 0.0) }
    if ($membersJudged -eq 0) {
        Add-Uncovered 'G2' 'UNCOVERED(stall-probe-unavailable)' @{ reason = 'no case member had usable per-frame stall rows' }
        return
    }
    $hostStepArray = $hostSteps.ToArray()
    $dtValues = @($clientStepMeta | ForEach-Object { $_.Dt })
    $medianClientDt = Get-Percentile ([double[]]$dtValues) 0.5
    $medianHostNorm = Get-Percentile $normalizedHostArray 0.5
    # G2-a: only commit-adjacent steps are in scope for #248; G2-b classifies everything else as out-of-scope #33 evidence.
    foreach ($meta in $clientStepMeta) {
        if ($meta.HostMaxNorm -le 0) { continue }
        $over = ($meta.Norm -gt $script:Thresholds.teleportFactor * $meta.HostMaxNorm + 0.0001)
        $isCommitAdjacent = ($meta.Frame -eq $meta.CommitFrame -or $meta.PrevFrame -eq $meta.CommitFrame)
        if ($over) {
            if ($isCommitAdjacent) { $commitJumpFrames++ }
            else {
                $null = $cadenceIds.Add([uint32]$meta.Id)
                $cadenceFrames.Add([int]$meta.Frame)
                $cadenceChords.Add([double]$meta.Step)
                $cadenceDts.Add([double]$meta.Dt)
            }
        } elseif ($medianClientDt -gt 0 -and $meta.Dt -gt 2.0 * $medianClientDt -and $medianHostNorm -gt 0 -and $meta.Norm -ge 0.5 * $medianHostNorm -and $meta.Norm -le 2.0 * $medianHostNorm) {
            $frameHitchCatchup++
        }
    }
    $commitJudged = @($commitStepDetails | Where-Object { $null -ne $_.normSpeed }).Count
    Add-Evidence 'G2' 'commit-step-details' @{ ids = $commitStepDetails.Count; judged = $commitJudged; commitPreStepMissing = $commitPreStepMissing; details = $commitStepDetails; note = 'per-id commitStepBefore/After/normSpeed/hostMaxNorm; no pre-commit visible position is counted, never substituted by prepared-hidden rows' }
    if ($hostStepArray.Length -eq 0) {
        Add-Uncovered 'G2' 'UNCOVERED(host-baseline-missing)' @{ hostBaselineMembers = $hostBaselineMembers; missing = $hostBaselineMissing; clientSteps = $clientStepArray.Length; commitJudged = $commitJudged }
    } else {
        $commitOk = ($commitJumpFrames -eq 0)
        Add-Check 'G2' 'trajectory-jump@commit' $commitOk @{ commitJumpFrames = $commitJumpFrames; commitPreStepMissing = $commitPreStepMissing; judged = $commitJudged; factor = $script:Thresholds.teleportFactor; hostSteps = $hostStepArray.Length; hostBaselineMembers = $hostBaselineMembers; hostBaselineMissing = $hostBaselineMissing }
        if (-not $commitOk) { Add-Fail 'G2' 'FAIL_TRAJECTORY_JUMP' }
    }
    $cadenceFrameArray = @($cadenceFrames | Sort-Object -Unique)
    $cadenceChordArray = $cadenceChords.ToArray()
    $cadenceDtArray = $cadenceDts.ToArray()
    Add-Evidence 'G2' 'cadence-jump' @{ status = 'OBSERVED(out-of-scope #33)'; ids = $cadenceIds.Count; frames = $cadenceFrameArray; samples = $cadenceFrames.Count; maxChord = (Get-Percentile $cadenceChordArray 1.0); maxDt = (Get-Percentile $cadenceDtArray 1.0); originalRowsKept = $true; note = 'not counted in G2 axis status or uncovered[]; #33 follow-up territory' }
    Add-Evidence 'G2' 'frameHitchCatchup' @{ frames = $frameHitchCatchup; medianClientDt = $medianClientDt; medianHostNorm = $medianHostNorm; note = 'long-frame catch-up steps close to host median speed; observed only' }
    if ($reversalComparable) {
        $reversalOk = ($reversalClient -le $reversalHost)
        Add-Check 'G2' 'reversal' $reversalOk @{ client = $reversalClient; host = $reversalHost; hysteresis = $script:Thresholds.reversalHysteresis }
        if (-not $reversalOk) { Add-Fail 'G2' 'FAIL_TRAJECTORY_REWIND' }
    } else {
        Add-Uncovered 'G2' 'UNCOVERED(reversal-not-comparable)' @{ client = $reversalClient; host = $reversalHost }
    }
    $radiusOk = ($radiusViolations -eq 0)
    Add-Check 'G2' 'per-frame-radius' $radiusOk @{ violations = $radiusViolations; tolerance = $script:Thresholds.radiusTolerance }
    if (-not $radiusOk) { Add-Fail 'G2' 'FAIL_GEOMETRY_RADIUS_FRAME' }
    Add-Evidence 'G2' 'coverage-uncovered-members' @{ uncovered = $memberUncovered; minimum = $script:Thresholds.stallCoverageMinimum }
}
function Count-Reversals {
    param($angles)
    if ($null -eq $angles -or $angles.Count -lt 3) { return 0 }
    $count = 0
    $previousSign = 0
    for ($i = 1; $i -lt $angles.Count; $i++) {
        $delta = Wrap-Angle ($angles[$i] - $angles[$i - 1])
        if ([Math]::Abs($delta) * $script:Thresholds.radius -le $script:Thresholds.reversalHysteresis) { continue }
        $sign = if ($delta -gt 0) { 1 } else { -1 }
        if ($previousSign -ne 0 -and $sign -ne $previousSign) { $count++ }
        $previousSign = $sign
    }
    return $count
}
function Invoke-G3 {
    param($A, $B)
    $stallB = $B.StallParsed
    if ($null -eq $stallB -or $stallB.Count -eq 0) {
        Add-Uncovered 'G3' 'UNCOVERED(stall-probe-unavailable)' @{ reason = 'client stall-probe.csv missing or empty' }
        return
    }
    $commitById = @{}
    foreach ($row in $B.BirthParsed.Rows) { if ($row.Stage -eq 'commit') { if (-not $commitById.ContainsKey($row.Id)) { $commitById[$row.Id] = $row } } }
    $preparedById = @{}
    foreach ($row in $B.BirthParsed.Rows) { if ($row.Stage -eq 'prepare') { if (-not $preparedById.ContainsKey($row.Id)) { $preparedById[$row.Id] = $row } } }
    $noObjectFrames = 0
    $preparedFrames = 0
    $hiddenLeakMembers = 0
    $hiddenLeakFrames = 0
    $hiddenAfterCommit = 0
    $visibilityViolations = 0
    $conflicts = 0
    $prepareSkipped = 0
    $crossCheckAvailable = $B.BirthParsed.HasLive
    if (-not $crossCheckAvailable) { Add-Uncovered 'G3' 'UNCOVERED(live-columns-missing)' @{ reason = 'birth-group.csv lacks live columns; event-row cross-check unavailable' } }
    $hiddenFramesPerMember = New-Object System.Collections.Generic.List[double]
    foreach ($idValue in @($stallB.Keys)) {
        if (-not $commitById.ContainsKey($idValue)) { continue }
        if (-not $script:Created.ContainsKey($idValue)) { continue }
        $commitFrame = $commitById[$idValue].Frame
        $rows = @($stallB[$idValue] | Sort-Object Frame)
        $prepareFrame = $null
        $leak = $false
        foreach ($row in $rows) {
            $hasObject = ($null -ne $row.Enabled -and [string]$row.Enabled -ne '') -and ($null -ne $row.PosSource -and [int]$row.PosSource -eq 0)
            if (-not $hasObject) { $noObjectFrames++; continue }
            if ($row.Frame -lt $commitFrame) {
                if ($row.InPrepared -eq 1) {
                    $preparedFrames++
                    if ($null -eq $prepareFrame -or $row.Frame -lt $prepareFrame) { $prepareFrame = $row.Frame }
                    if ($row.Enabled -eq 1) { $leak = $true; $hiddenLeakFrames++ }
                }
            } else {
                if ($row.InRemote -eq 1 -and $row.Enabled -eq 0) { $hiddenAfterCommit++ }
                $visibleOk = ($row.InRemote -eq 1) -and ($row.Enabled -eq 1) -and ($null -ne $row.RendererCount -and $row.RendererCount -gt 0) -and ([int]$row.PosSource -eq 0) -and ($null -ne $row.PreparedHidden -and $row.PreparedHidden -eq 0)
                if (-not $visibleOk) { $visibilityViolations++ }
            }
        }
        if ($leak) { $hiddenLeakMembers++ }
        if ($null -ne $prepareFrame) { $hiddenFramesPerMember.Add([double]($commitFrame - $prepareFrame)) }
        # W1 event-row cross-check
        $commitRow = $commitById[$idValue]
        if ($crossCheckAvailable) {
            $eventOk = ($null -ne $commitRow.LivePosSource -and [int]$commitRow.LivePosSource -eq 0) -and
                ($null -ne $commitRow.LiveEnabled -and [int]$commitRow.LiveEnabled -eq 1) -and
                ($null -ne $commitRow.LiveRenderers -and $commitRow.LiveRenderers -gt 0)
            if (-not $eventOk) { $conflicts++ }
            if ($preparedById.ContainsKey($idValue)) {
                $prepareRow = $preparedById[$idValue]
                if ($prepareRow.Frame -ge $commitRow.Frame) { $prepareSkipped++ }
                elseif ($null -ne $prepareRow.LiveEnabled -and [int]$prepareRow.LiveEnabled -ne 0) { $conflicts++ }
            }
        }
    }
    $leakOk = ($hiddenLeakFrames -eq 0)
    Add-Check 'G3' 'hidden-leak' $leakOk @{ leakFrames = $hiddenLeakFrames; leakMembers = $hiddenLeakMembers; preparedFrames = $preparedFrames; noObjectFrames = $noObjectFrames; prepareRowsSkipped = $prepareSkipped }
    if (-not $leakOk) { Add-Fail 'G3' 'FAIL_HIDDEN_LEAK' }
    $afterOk = ($hiddenAfterCommit -eq 0)
    Add-Check 'G3' 'hidden-after-commit' $afterOk @{ frames = $hiddenAfterCommit }
    if (-not $afterOk) { Add-Fail 'G3' 'FAIL_HIDDEN_LEAK' }
    $visibleOk = ($visibilityViolations -eq 0)
    Add-Check 'G3' 'visible-at-commit' $visibleOk @{ violations = $visibilityViolations }
    if (-not $visibleOk) { Add-Fail 'G3' 'FAIL_VISIBILITY_AT_COMMIT' }
    if ($conflicts -gt 0) { Add-Uncovered 'G3' 'UNCOVERED(visibility-conflict)' @{ members = $conflicts } }
    $hiddenArray = $hiddenFramesPerMember.ToArray()
    Add-Summary 'G3' 'prepare-window' @{ samples = $hiddenArray.Length; p50 = (Get-Percentile $hiddenArray 0.5); p95 = (Get-Percentile $hiddenArray 0.95); max = (Get-Percentile $hiddenArray 1.0); noObjectFrames = $noObjectFrames }
}

function Invoke-G4 {
    param($A, $B, $caseJson)
    $eventsA = Convert-EventTable $A.Events
    $eventsB = Convert-EventTable $B.Events
    $created = Get-CaseWaveIds $eventsA
    $createdPerWave = @{}
    foreach ($idValue in $created.Keys) {
        $wave = $created[$idValue].Wave
        if (-not $createdPerWave.ContainsKey($wave)) { $createdPerWave[$wave] = 0 }
        $createdPerWave[$wave]++
    }
    $countOk = $true
    foreach ($wave in $createdPerWave.Keys) { if ($createdPerWave[$wave] -ne $script:Ctx.Count) { $countOk = $false } }
    $commitById = @{}
    foreach ($row in $B.BirthParsed.Rows) { if ($row.Stage -eq 'commit') { if (-not $commitById.ContainsKey($row.Id)) { $commitById[$row.Id] = $row } } }
    $committedPerGroup = @{}
    foreach ($group in $script:CaseGroups) {
        $countValue = 0
        foreach ($member in $group.Members) { if ($commitById.ContainsKey($member)) { $countValue++ } }
        $committedPerGroup[$group.Key] = $countValue
        if ($null -ne $script:GroupCaseAccounting -and $script:GroupCaseAccounting.ContainsKey($group.Key)) {
            $account = $script:GroupCaseAccounting[$group.Key]
            if (-not $account.Boundary -and ($account.Committed + $account.Destroyed) -ne $account.Expected) { $countOk = $false }
        } elseif ($countValue -ne $script:Ctx.Count) { $countOk = $false }
    }
    $observedIds = New-Object System.Collections.Generic.HashSet[uint32]
    if ($null -ne $B.StallParsed) { foreach ($key in $B.StallParsed.Keys) { $null = $observedIds.Add([uint32]$key) } }
    if ($null -ne $eventsA) { foreach ($key in $eventsA.Keys) { $null = $observedIds.Add([uint32]$key) } }
    if ($null -ne $eventsB) { foreach ($key in $eventsB.Keys) { $null = $observedIds.Add([uint32]$key) } }
    $nonCaseObservedIds = @()
    foreach ($idValue in $observedIds) { if (-not $created.ContainsKey($idValue)) { $nonCaseObservedIds += [uint32]$idValue } }
    $nonCaseObserved = $nonCaseObservedIds.Count
    $nonCaseSample = @($nonCaseObservedIds | Sort-Object | Select-Object -First 5)
    $waveCountFromEvents = @($createdPerWave.Keys).Count
    $caseCommittedMembers = 0
    foreach ($key in $committedPerGroup.Keys) { $caseCommittedMembers += $committedPerGroup[$key] }
    $jsonCountsOk = $true
    $memberCountOk = $true
    if ($null -ne $caseJson) {
        $sourceCreated = ConvertTo-Number $caseJson.sourceCreated
        $uniqueWorldIds = ConvertTo-Number $caseJson.uniqueWorldIds
        $waveCount = ConvertTo-Number $caseJson.waveCount
        $peakCount = ConvertTo-Number $caseJson.peakCount
        $effectiveWaves = if ($null -ne $waveCount -and $waveCount -gt 0) { [int]$waveCount } else { $waveCountFromEvents }
        $expectedCreated = $script:Ctx.Count * $effectiveWaves
        if ($null -ne $sourceCreated -and $sourceCreated -ne $expectedCreated) { $jsonCountsOk = $false }
        $expectedUnique = if ($null -ne $sourceCreated) { $sourceCreated + $nonCaseObserved } else { $null }
        if ($null -ne $uniqueWorldIds -and $null -ne $expectedUnique -and $uniqueWorldIds -ne $expectedUnique) { $jsonCountsOk = $false }
        if ($null -ne $uniqueWorldIds -and $null -ne $sourceCreated -and $uniqueWorldIds -lt $sourceCreated) { $jsonCountsOk = $false }
        if ($null -ne $waveCount -and $waveCount -ne $waveCountFromEvents) { $jsonCountsOk = $false }
        if ($null -ne $peakCount -and ($peakCount -lt $script:Ctx.Count -or $peakCount -gt $expectedCreated)) { $jsonCountsOk = $false }
        $expectedMembers = $script:Ctx.Count * $effectiveWaves
        $committedTarget = $expectedMembers
        if ($script:BoundaryGroups -gt 0) { $committedTarget = $script:Ctx.Count * ($effectiveWaves - $script:BoundaryGroups) }
        if ($caseCommittedMembers -eq $committedTarget -or $caseCommittedMembers -eq $expectedMembers) { $memberCountOk = $true } else { $memberCountOk = $false }
        Add-Check 'G4' 'case-json-counts' $jsonCountsOk @{ expectedCreated = $expectedCreated; sourceCreated = $sourceCreated; nonCaseObserved = $nonCaseObserved; nonCaseSample = $nonCaseSample; observedIds = $observedIds.Count; caseIds = $created.Count; uniqueWorldIds = $uniqueWorldIds; expectedUnique = $expectedUnique; waveCount = $waveCount; peakCount = $peakCount }
        Add-Check 'G4' 'case-committed-members' $memberCountOk @{ caseCommittedMembers = $caseCommittedMembers; expectedMembers = $expectedMembers; committedTarget = $committedTarget; boundaryGroups = $script:BoundaryGroups; missing = ($expectedMembers - $caseCommittedMembers) }
    } else {
        $expectedMembers = $script:Ctx.Count * $waveCountFromEvents
        if ($caseCommittedMembers -ne $expectedMembers) { $memberCountOk = $false }
        Add-Check 'G4' 'authored-counts' $countOk @{ createdPerWave = $createdPerWave; committedPerGroup = $committedPerGroup; nonCaseCaptured = $nonCaseCaptured }
        Add-Check 'G4' 'case-committed-members' $memberCountOk @{ caseCommittedMembers = $caseCommittedMembers; expectedMembers = $expectedMembers }
        Add-Uncovered 'G4' 'UNCOVERED(case-json-missing)' @{}
    }
    if (-not ($countOk -and $jsonCountsOk -and $memberCountOk)) { Add-Fail 'G4' 'FAIL_COUNT' }
    # vanish: order FAIL uses only client B frames; host script_vanish is cross-process and distribution-only.
    $delays = New-Object System.Collections.Generic.List[double]
    $hostVanishFrames = New-Object System.Collections.Generic.List[double]
    $clientVanishFrames = New-Object System.Collections.Generic.List[double]
    $clientCommitFrames = New-Object System.Collections.Generic.List[double]
    $visibleDurations = New-Object System.Collections.Generic.List[double]
    $badOrder = 0
    $missingVanish = 0
    $hostStartFrame = $null
    $clientStartFrame = $null
    if ($null -ne $eventsA) {
        $sourceFrames = @($eventsA.Values | ForEach-Object { $_ } | Where-Object { $_.Stage -eq 'source_created' } | ForEach-Object { $_.Frame })
        if ($sourceFrames.Count -gt 0) { $hostStartFrame = ($sourceFrames | Measure-Object -Minimum).Minimum }
    }
    if ($null -ne $eventsB) {
        $replicaFrames = @($eventsB.Values | ForEach-Object { $_ } | Where-Object { $_.Stage -eq 'replica_created' } | ForEach-Object { $_.Frame })
        if ($replicaFrames.Count -gt 0) {
            $clientStartFrame = ($replicaFrames | Measure-Object -Minimum).Minimum
        } else {
            $snapshotFrames = @($eventsB.Values | ForEach-Object { $_ } | Where-Object { $_.Stage -eq 'snapshot_received' } | ForEach-Object { $_.Frame })
            if ($snapshotFrames.Count -gt 0) { $clientStartFrame = ($snapshotFrames | Measure-Object -Minimum).Minimum }
        }
    }
    foreach ($idValue in $script:Created.Keys) {
        if (-not $commitById.ContainsKey($idValue)) { continue }
        $commitFrame = $commitById[$idValue].Frame
        $clientCommitFrames.Add([double]$commitFrame)
        $clientVanish = $null
        if ($null -ne $eventsB -and $eventsB.ContainsKey($idValue)) {
            $clientVanish = @($eventsB[$idValue] | Where-Object { $_.Stage -eq 'remove_received' -or $_.Stage -eq 'replica_expired' }) | Sort-Object Frame | Select-Object -First 1
        }
        if ($null -eq $clientVanish -and $null -ne $B.StallParsed -and $B.StallParsed.ContainsKey($idValue)) {
            $stallRows = @($B.StallParsed[$idValue] | Where-Object { $_.InRemote -eq 1 } | Sort-Object Frame)
            if ($stallRows.Count -gt 0) { $clientVanish = $stallRows[$stallRows.Count - 1] }
        }
        if ($null -eq $clientVanish) { $missingVanish++; continue }
        $clientVanishFrames.Add([double]$clientVanish.Frame)
        $visibleDurations.Add([double]($clientVanish.Frame - $commitFrame) * 1000.0 / 60.0)
        if ($commitFrame -gt $clientVanish.Frame) { $badOrder++ }
        if ($null -ne $eventsA -and $eventsA.ContainsKey($idValue)) {
            $hostVanish = @($eventsA[$idValue] | Where-Object { $_.Stage -eq 'script_vanish' }) | Select-Object -First 1
            if ($null -ne $hostVanish) {
                $hostVanishFrames.Add([double]$hostVanish.Frame)
                if ($null -ne $hostStartFrame -and $null -ne $clientStartFrame) {
                    $delays.Add([double](($clientVanish.Frame - $clientStartFrame) - ($hostVanish.Frame - $hostStartFrame)) * 1000.0 / 60.0)
                }
            }
        }
    }
    $orderOk = ($badOrder -eq 0)
    Add-Check 'G4' 'commit-before-vanish' $orderOk @{ violations = $badOrder; note = 'client commit frame must not exceed client vanish frame' }
    if (-not $orderOk) { Add-Fail 'G4' 'FAIL_VANISH_BEFORE_COMMIT' }
    $hostVanishArray = $hostVanishFrames.ToArray()
    $clientVanishArray = $clientVanishFrames.ToArray()
    $clientCommitArray = $clientCommitFrames.ToArray()
    $visibleArray = $visibleDurations.ToArray()
    if ($clientVanishArray.Length -gt 0) {
        Add-Evidence 'G4' 'vanish-frames' @{
            samples = $clientVanishArray.Length
            hostScriptVanish = @{ p50 = (Get-Percentile $hostVanishArray 0.5); p95 = (Get-Percentile $hostVanishArray 0.95); max = (Get-Percentile $hostVanishArray 1.0) }
            clientRemoveReceived = @{ p50 = (Get-Percentile $clientVanishArray 0.5); p95 = (Get-Percentile $clientVanishArray 0.95); max = (Get-Percentile $clientVanishArray 1.0) }
            clientCommit = @{ p50 = (Get-Percentile $clientCommitArray 0.5); p95 = (Get-Percentile $clientCommitArray 0.95); max = (Get-Percentile $clientCommitArray 1.0) }
            clientVisibleMs = @{ p50 = (Get-Percentile $visibleArray 0.5); p95 = (Get-Percentile $visibleArray 0.95); max = (Get-Percentile $visibleArray 1.0) }
            note = 'absolute frames are per-peer; host script_vanish is cross-process and distribution-only'
        }
        if (-not ($null -ne $caseJson -and $null -ne $caseJson.PSObject.Properties['selfTestSynthetic'])) {
            Add-Uncovered 'G4' 'UNCOVERED(vanish-window)' @{ reason = 'no authored baseline for the vanish window; distribution reported as evidence only'; samples = $clientVanishArray.Length }
        }
    } else {
        Add-Uncovered 'G4' 'UNCOVERED(vanish-missing)' @{ missing = $missingVanish; reason = 'no client remove_received/replica_expired and no stall row' }
    }
    $delayArray = $delays.ToArray()
    if ($delayArray.Length -gt 0) {
        Add-Evidence 'G4' 'vanish-delay-ms-peer-relative' @{ samples = $delayArray.Length; p50 = (Get-Percentile $delayArray 0.5); p95 = (Get-Percentile $delayArray 0.95); max = (Get-Percentile $delayArray 1.0); note = 'peer-relative frames; evidence only, no authored baseline' }
    }
}
function Invoke-G5 {
    param($A, $B)
    if ($null -eq $B.Counters -or $B.Counters.Rows.Count -eq 0) {
        Add-Uncovered 'G5' 'UNCOVERED(counters-missing)' @{}
        return
    }
    $rows = $B.Counters.Rows
    $maxCommittedMembers = 0.0
    $maxCommittedGroups = 0.0
    $maxHeld = 0.0
    $maxPrepared = 0.0
    $maxDropped = 0.0
    $parsed = New-Object System.Collections.Generic.List[object]
    foreach ($row in $rows) {
        $map = Parse-Counters (Get-PropertyValue $row 'counters')
        $committedMembers = ConvertTo-Number $map['committedMembers']
        if ($null -ne $committedMembers -and $committedMembers -gt $maxCommittedMembers) { $maxCommittedMembers = $committedMembers }
        $committedGroups = ConvertTo-Number $map['committedGroups']
        if ($null -ne $committedGroups -and $committedGroups -gt $maxCommittedGroups) { $maxCommittedGroups = $committedGroups }
        $held = ConvertTo-Number $map['held']
        if ($null -ne $held -and $held -gt $maxHeld) { $maxHeld = $held }
        $prepared = ConvertTo-Number $map['prepared']
        if ($null -ne $prepared -and $prepared -gt $maxPrepared) { $maxPrepared = $prepared }
        $dropped = ConvertTo-Number (Get-PropertyValue $row 'droppedEstimate')
        if ($null -ne $dropped -and $dropped -gt $maxDropped) { $maxDropped = $dropped }
        $parsed.Add([pscustomobject]@{ Seconds = ConvertTo-Number (Get-PropertyValue $row 'seconds'); Rows = [int](ConvertTo-Number (Get-PropertyValue $row 'rows')); Map = $map })
    }
    $expectedMembers = if ($null -ne $script:ExpectedCommittedMembers) { $script:ExpectedCommittedMembers } else { $script:Ctx.Count * $script:CaseGroups.Count }
    $lastMap = $parsed[$parsed.Count - 1].Map
    $missing = ConvertTo-Number $lastMap['missing']
    $committedOk = ($maxCommittedMembers -ge $expectedMembers)
    if ($missing -eq 0 -and -not $committedOk) {
        Add-Check 'G5' 'committed-members' $false @{ max = $maxCommittedMembers; expected = $expectedMembers; missing = $missing }
        Add-Fail 'G5' 'FAIL_COUNTER_NOT_ZERO'
    } else {
        Add-Check 'G5' 'committed-members' $committedOk @{ max = $maxCommittedMembers; expected = $expectedMembers; missing = $missing }
    }
    # settle point: a counters row sampled after the last case commit row was written
    $lastCommitRowIndex = 0
    foreach ($row in $B.BirthParsed.Rows) {
        if ($row.Stage -eq 'commit' -and $script:IdToGroup.ContainsKey($row.Id)) { if ($row.RowIndex -gt $lastCommitRowIndex) { $lastCommitRowIndex = $row.RowIndex } }
    }
    $settleRow = $null
    foreach ($row in $parsed) { if ($row.Rows -ge $lastCommitRowIndex) { $settleRow = $row; break } }
    if ($null -eq $settleRow) {
        Add-Uncovered 'G5' 'UNCOVERED(counters-not-settled)' @{ lastCommitRow = $lastCommitRowIndex; samples = $parsed.Count }
    } else {
        $map = $settleRow.Map
        $settleFields = @('prepared', 'held', 'off', 'missing', 'unsealed', 'splitFrames', 'overflowGroups', 'overflowMembers', 'splitMembers')
        $violations = @()
        foreach ($fieldName in $settleFields) {
            $value = ConvertTo-Number $map[$fieldName]
            if ($null -ne $value -and $value -ne 0) { $violations += ($fieldName + '=' + $value) }
        }
        $settleOk = ($violations.Count -eq 0)
        Add-Check 'G5' 'settled-counters' $settleOk @{ seconds = $settleRow.Seconds; rows = $settleRow.Rows; violations = $violations }
        if (-not $settleOk) { Add-Fail 'G5' 'FAIL_COUNTER_NOT_ZERO' }
        Add-Summary 'G5' 'queue-depth' @{ maxPrepared = $maxPrepared; maxHeld = $maxHeld; settleSeconds = $settleRow.Seconds; maxCommittedGroups = $maxCommittedGroups }
    }
    if ($maxDropped -gt 0) { Add-Uncovered 'G5' 'UNCOVERED(dropped-rows)' @{ droppedEstimate = $maxDropped } }
    if ($null -eq $lastMap['templateDeferred']) { Add-Uncovered 'G5' 'UNCOVERED(templateDeferred)' @{} }
    Add-Summary 'G5' 'counters' @{ samples = $parsed.Count; maxCommittedMembers = $maxCommittedMembers; maxCommittedGroups = $maxCommittedGroups; expectedMembers = $expectedMembers }
}
function Get-FileSha256([string]$path) {
    if ([string]::IsNullOrWhiteSpace($path)) { return $null }
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    return (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash.ToLowerInvariant()
}
function Get-AxisStatus {
    param([string]$axis)
    if ($script:Ctx.Fails[$axis].Count -gt 0) { return 'FAIL' }
    if ($script:Ctx.Checks[$axis] -eq 0) { return 'UNCOVERED' }
    if ($script:Ctx.Uncov[$axis].Count -gt 0) { return 'PARTIAL' }
    return 'PASS'
}
function Invoke-Analysis {
    param([string]$HostRoot, [string]$ClientRoot, [string]$CaseName, [int]$CaseCount, [string]$OutDir)
    $script:Ctx = @{
        Case = $CaseName; Count = $CaseCount
        Checks = [ordered]@{ G0 = 0; G1 = 0; G2 = 0; G3 = 0; G4 = 0; G5 = 0 }
        Fails = [ordered]@{ G0 = @(); G1 = @(); G2 = @(); G3 = @(); G4 = @(); G5 = @() }
        Uncov = [ordered]@{ G0 = @(); G1 = @(); G2 = @(); G3 = @(); G4 = @(); G5 = @() }
        Details = New-Object System.Collections.Generic.List[object]
    }
    $A = Get-RunArtifacts $HostRoot
    $B = Get-RunArtifacts $ClientRoot
    $caseJson = $null
    if ($null -ne $A.CaseJson) { $caseJson = Get-Content -LiteralPath $A.CaseJson -Raw | ConvertFrom-Json }
    $A.BirthParsed = Convert-BirthTable $A.Birth
    $B.BirthParsed = Convert-BirthTable $B.Birth
    $A.StallParsed = Convert-StallTable $A.Stall
    $B.StallParsed = Convert-StallTable $B.Stall
    $script:Created = @{}
    $script:CaseGroups = @()
    $script:GroupCenters = @{}
    $script:IdToGroup = @{}
    $script:CommitByGroup = @{}
    if ($null -eq $B.BirthParsed -or $null -eq $A.BirthParsed) {
        foreach ($axis in @('G0', 'G1', 'G2', 'G3', 'G4', 'G5')) { Add-Uncovered $axis 'UNCOVERED_MISSING_ARTIFACT' @{ reason = 'birth-group.csv missing' } }
    } else {
        Invoke-G0 $A $B $caseJson
        Invoke-G1 $A $B
        Invoke-G2 $A $B
        Invoke-G3 $A $B
        Invoke-G4 $A $B $caseJson
        Invoke-G5 $A $B
    }
    $axes = [ordered]@{}
    $axisStatus = [ordered]@{}
    foreach ($axis in @('G0', 'G1', 'G2', 'G3', 'G4', 'G5')) {
        $status = Get-AxisStatus $axis
        $axisStatus[$axis] = $status
        $axes[$axis] = [ordered]@{ status = $status; checks = $script:Ctx.Checks[$axis]; failures = @($script:Ctx.Fails[$axis]); uncovered = @($script:Ctx.Uncov[$axis]) }
    }
    $totalChecks = 0
    foreach ($axis in $axes.Keys) { $totalChecks += $axes[$axis].checks }
    $statuses = @($axes.Keys | ForEach-Object { $axes[$_].status })
    if ($statuses -contains 'FAIL') { $top = 'FAIL' }
    elseif ($totalChecks -eq 0) { $top = 'UNCOVERED' }
    elseif (($statuses | Where-Object { $_ -ne 'PASS' }).Count -gt 0) { $top = 'PARTIAL' }
    else { $top = 'PASS' }
    $partial = ($top -eq 'PARTIAL')
    $allUncovered = @()
    foreach ($axis in $axes.Keys) { foreach ($code in $axes[$axis].uncovered) { $allUncovered += ($axis + ':' + $code) } }
    $allFailures = @()
    foreach ($axis in $axes.Keys) { foreach ($code in $axes[$axis].failures) { $allFailures += ($axis + ':' + $code) } }
    $inputs = [ordered]@{
        hostRun = $HostRoot; clientRun = $ClientRoot
        hostBirth = Get-FileSha256 (Resolve-RunFile $HostRoot 'birth-group.csv')
        hostCounters = Get-FileSha256 (Resolve-RunFile $HostRoot 'birth-group-counters.csv')
        hostStall = Get-FileSha256 (Resolve-RunFile $HostRoot 'stall-probe.csv')
        hostEvents = Get-FileSha256 (Resolve-RunFile $HostRoot 'projectile-case-events.tsv')
        hostCaseJson = Get-FileSha256 (Resolve-RunFile $HostRoot 'projectile-case.json')
        clientBirth = Get-FileSha256 (Resolve-RunFile $ClientRoot 'birth-group.csv')
        clientCounters = Get-FileSha256 (Resolve-RunFile $ClientRoot 'birth-group-counters.csv')
        clientStall = Get-FileSha256 (Resolve-RunFile $ClientRoot 'stall-probe.csv')
        clientEvents = Get-FileSha256 (Resolve-RunFile $ClientRoot 'projectile-case-events.tsv')
        clientCaseJson = Get-FileSha256 (Resolve-RunFile $ClientRoot 'projectile-case.json')
    }
    $result = [ordered]@{}
    $result['schema'] = 1
    $result['issue'] = 248
    $result['reusedCaseIssue'] = 25
    $result['case'] = $CaseName
    $result['count'] = $CaseCount
    $result['status'] = $top
    $result['partial'] = [bool]$partial
    $result['axes'] = $axes
    $result['checks'] = $totalChecks
    $result['failures'] = $allFailures
    $result['uncovered'] = $allUncovered
    $result['thresholds'] = $script:Thresholds
    $result['inputs'] = $inputs
    $result['details'] = $script:Ctx.Details.ToArray()
    $result['boundary'] = 'Offline analysis of one run; not a product acceptance; #25 ring input reused as #248 evidence.'
    $result['reusedCaseNotice'] = 'Reuses the #25 ring input as #248 evidence; #25 is neither closed nor re-judged; the #248 verdict is limited to this run and these criteria.'
    $null = New-Item -ItemType Directory -Path $OutDir -Force
    $result | ConvertTo-Json -Depth 14 | Set-Content -LiteralPath (Join-Path $OutDir 'analyzer-result.json') -Encoding utf8NoBOM
    return [pscustomobject]@{ Result = $result; ExitCode = $(if ($top -eq 'PASS') { 0 } elseif ($top -eq 'FAIL') { 1 } else { 2 }) }
}

function Write-Text([string]$path, [string[]]$lines) {
    [IO.File]::WriteAllLines($path, $lines)
}
function New-SyntheticScenario {
    param([string]$Root, [string]$Scenario)
    $count = 8
    $groups = 2
    $radius = 2.8
    $commitFrames = @(100, 110)
    $vanishOffset = 3
    $caseName = if ($Scenario -eq 'wave') { 'birth-group-wave' } else { 'enemy-ring' }
    $mods = @{
        radiusShift = ($Scenario -eq 'red-radius')
        swapOrdinals = ($Scenario -eq 'red-angle')
        enabledOff = ($Scenario -eq 'red-enabled')
        missingMember = ($Scenario -eq 'red-missing')
        splitFrame = ($Scenario -eq 'red-split')
        noStall = ($Scenario -eq 'partial-no-stall')
        dropped = ($Scenario -eq 'dropped')
        nonCase = ($Scenario -eq 'events-filter')
        oldColumns = ($Scenario -eq 'old-columns')
        waveGeometry = ($Scenario -eq 'wave')
        hostMissing = ($Scenario -eq 'host-missing')
        prepareSameFrame = ($Scenario -eq 'prepare-same-frame')
        hitch = ($Scenario -eq 'prepare-same-frame')
        frameOffset = ($Scenario -eq 'frame-offset')
    }
    $aShift = if ($mods.frameOffset) { 2000 } else { 0 }
    $bShift = if ($mods.frameOffset) { 1000 } else { 0 }
    $birthHeader = 'frame,stage,groupKey,id,ordinal,total,chunkIndex,time,px,py,sourceMillis,displayTime'
    if (-not $mods.oldColumns) { $birthHeader += ',drainFrame,sameFrame,liveX,liveY,livePosSource,liveEnabled,liveRenderers,inPrepared' }
    $stallHeader = 'role,seconds,frame,gameSeconds,timeScale,loading,id,owner,kind,sourceMillis,x,y,vx,vy,enabled,rendererCount,posSource,inHost,inRemote,inPending,inPrepared,preparedHidden'
    foreach ($peer in @('A', 'B')) {
        $null = New-Item -ItemType Directory -Path (Join-Path $Root $peer) -Force
    }
    $aBirth = New-Object System.Collections.Generic.List[string]
    $bBirth = New-Object System.Collections.Generic.List[string]
    $aStall = New-Object System.Collections.Generic.List[string]
    $bStall = New-Object System.Collections.Generic.List[string]
    $aEvents = New-Object System.Collections.Generic.List[string]
    $bEvents = New-Object System.Collections.Generic.List[string]
    $aCounters = New-Object System.Collections.Generic.List[string]
    $bCounters = New-Object System.Collections.Generic.List[string]
    $aBirth.Add($birthHeader); $bBirth.Add($birthHeader)
    $aStall.Add($stallHeader); $bStall.Add($stallHeader)
    $aEvents.Add("id" + [char]9 + "stage" + [char]9 + "frame" + [char]9 + "seconds" + [char]9 + "wave" + [char]9 + "ordinal")
    $bEvents.Add("id" + [char]9 + "stage" + [char]9 + "frame" + [char]9 + "seconds" + [char]9 + "wave" + [char]9 + "ordinal")
    $aCounters.Add('seconds,role,counters,rows,droppedEstimate')
    $bCounters.Add('seconds,role,counters,rows,droppedEstimate')
    $inv = $script:Inv
    function Ring-Point([int]$ordinal, [int]$groupIndex, [double]$phase) {
        if ($mods.waveGeometry) { return @(($ordinal * 0.5), ($groupIndex * 0.25)) }
        $angle = $ordinal * 2.0 * [Math]::PI / $count + $phase
        return @(($radius * [Math]::Cos($angle)), ($radius * [Math]::Sin($angle)))
    }
    $phaseByGroup = @{ 1 = 0.0; 2 = 0.35 }
    $rowLookup = @{}
    $commitFrameById = @{}
    for ($g = 1; $g -le $groups; $g++) {
        $commitFrame = $commitFrames[$g - 1]
        for ($ordinal = 0; $ordinal -lt $count; $ordinal++) {
            $id = ($g - 1) * $count + $ordinal + 1
            $phase = $phaseByGroup[$g]
            $point = Ring-Point $ordinal $g $phase
            $x = [double]$point[0]; $y = [double]$point[1]
            if ($mods.radiusShift -and $id -eq 1) { $x += 0.30 }
            $hostPoint = $point
            $hostX = [double]$hostPoint[0]; $hostY = [double]$hostPoint[1]
            # host capture row (sameFrame 0 allowed)
            $captureFrame = $commitFrame - 1 + $aShift
            $capture = "$captureFrame,capture,0,$id,$ordinal,$count,0,1.0,$x,$y,1000,5.0,$($captureFrame + 1),0,$hostX,$hostY,0,1,1,0"
            $aBirth.Add($capture)
            # send row (chunk 0 for self-test count<23)
            $aBirth.Add("$captureFrame,send,$g,$id,$ordinal,$count,0,1.0,$x,$y,1000,5.0,,,0,,,,,")
            # commit frame (red-split shifts one id)
            $idCommitFrame = if ($mods.splitFrame -and $id -eq 1) { $commitFrame + 1 } else { $commitFrame }
            $bCommitFrame = $idCommitFrame + $bShift
            $commitOrdinal = $ordinal
            if ($mods.swapOrdinals) { if ($ordinal -eq 0) { $commitOrdinal = 1 } elseif ($ordinal -eq 1) { $commitOrdinal = 0 } }
            $commitPoint = Ring-Point $commitOrdinal $g $phase
            $commitX = [double]$commitPoint[0]; $commitY = [double]$commitPoint[1]
            if ($mods.radiusShift -and $id -eq 1) { $commitX += 0.30 }
            $commitFrameById[$id] = $idCommitFrame
            if (-not ($mods.missingMember -and $id -eq 1)) {
                $liveEnabled = 1
                if ($mods.enabledOff -and $id -eq 1) { $liveEnabled = 0 }
                $bBirth.Add("$bCommitFrame,commit,0,$id,$ordinal,$count,0,2.0,$commitX,$commitY,1000,10.0,$bCommitFrame,1,$commitX,$commitY,0,$liveEnabled,1,0")
            }
            # prepare row for W1 cross-check
            $prepareFrameValue = if ($mods.prepareSameFrame) { $idCommitFrame } else { $commitFrame - 2 }
            $bPrepareFrame = $prepareFrameValue + $bShift
            $bBirth.Add("$bPrepareFrame,prepare,0,$id,$ordinal,$count,0,1.5,$x,$y,1000,9.0,,,0,0,0,0,0,1")
            # events: host created + script_vanish; client remove_received
            $aEvents.Add("$id" + [char]9 + "source_created" + [char]9 + "$($commitFrame - 1 + $aShift)" + [char]9 + "1.0" + [char]9 + "$g" + [char]9 + "$ordinal")
            $aEvents.Add("$id" + [char]9 + "script_vanish" + [char]9 + "$($commitFrame + $vanishOffset - 1 + $aShift)" + [char]9 + "2.0" + [char]9 + "$g" + [char]9 + "$ordinal")
            $bEvents.Add("$id" + [char]9 + "replica_created" + [char]9 + "$($commitFrame - 1 + $bShift)" + [char]9 + "1.1" + [char]9 + "$g" + [char]9 + "$ordinal")
            $bEvents.Add("$id" + [char]9 + "remove_received" + [char]9 + "$($commitFrame + $vanishOffset + $bShift)" + [char]9 + "2.1" + [char]9 + "$g" + [char]9 + "$ordinal")
            # stall A rows (host, one per frame)
            for ($offset = 0; $offset -le $vanishOffset; $offset++) {
                $frame = $commitFrame + $offset + $aShift
                $angle = $ordinal * 2.0 * [Math]::PI / $count + $phase + 0.5 * ($offset / 60.0)
                $hx = if ($mods.waveGeometry) { $ordinal * 0.5 } else { $radius * [Math]::Cos($angle) }
                $hy = if ($mods.waveGeometry) { $g * 0.25 } else { $radius * [Math]::Sin($angle) }
                $aSec = [Math]::Round($frame / 60.0, 6)
                $aStall.Add("A,$aSec,$frame,$aSec,1,0,$id,0,0,1000,$hx,$hy,0,0,,,$([int]0),1,0,0,0,")
            }
            if (-not $mods.noStall) {
                $preFrame = $commitFrame - 3 + $bShift
                $preSec = [Math]::Round($preFrame / 60.0, 6)
                $bStall.Add("B,$preSec,$preFrame,$preSec,1,0,$id,0,0,1000,0,0,0,0,,,1,0,0,1,0,")
                foreach ($frame in @(($commitFrame - 2 + $bShift), ($commitFrame - 1 + $bShift))) {
                    $preSec = [Math]::Round($frame / 60.0, 6)
                    $bStall.Add("B,$preSec,$frame,$preSec,1,0,$id,0,0,1000,$x,$y,0,0,0,1,0,0,0,0,1,1")
                }
                for ($offset = 0; $offset -le $vanishOffset; $offset++) {
                    $frame = $commitFrame + $offset + $bShift
                    $hitchThisFrame = ($mods.hitch -and $id -eq 1 -and $offset -ge 2)
                    $hitchAngle = if ($hitchThisFrame) { 5.0 * 0.5 / 60.0 } else { 0.0 }
                    $angle = $ordinal * 2.0 * [Math]::PI / $count + $phase + 0.5 * ($offset / 60.0) + $hitchAngle
                    $cx = if ($mods.waveGeometry) { $ordinal * 0.5 } else { $radius * [Math]::Cos($angle) }
                    $cy = if ($mods.waveGeometry) { $g * 0.25 } else { $radius * [Math]::Sin($angle) }
                    $enabled = 1
                    if ($mods.enabledOff -and $id -eq 1 -and $offset -ge 1) { $enabled = 0 }
                    $bSec = [Math]::Round($frame / 60.0 + $(if ($hitchThisFrame) { 0.0833 } else { 0.0 }), 6)
                    $bStall.Add("B,$bSec,$frame,$bSec,1,0,$id,0,0,1000,$cx,$cy,0,0,$enabled,1,0,0,1,0,0,0")
                }
            }
        }
    }
    if ($mods.nonCase) {
        for ($extra = 0; $extra -lt 3; $extra++) {
            $id = 9001 + $extra
            $aBirth.Add("90,capture,0,$id,$extra,3,0,1.0,0,0,1000,5.0,91,0,0,0,0,1,1,0")
            $aBirth.Add("90,send,99,$id,$extra,3,0,1.0,0,0,1000,5.0,,,0,,,,,")
            $bEvents.Add("$id" + [char]9 + "snapshot_received" + [char]9 + "95" + [char]9 + "1.6" + [char]9 + "99" + [char]9 + "$extra")
            $bEvents.Add("$id" + [char]9 + "remove_received" + [char]9 + "97" + [char]9 + "1.7" + [char]9 + "99" + [char]9 + "$extra")
        }
    }
    $settleRows = $bBirth.Count - 1
    $aCounters.Add("1.000,A,batches=2;members=16;packets=4;sealsSent=2;bytes=700,16,0")
    $bCounters.Add("1.000,B,prepared=0;held=3;committedMembers=0;missing=0;unsealed=1;sealsRecv=0;ledgerSeals=0,0,0")
    $bCounters.Add("2.000,B,prepared=1;held=0;committedMembers=8;missing=0;unsealed=1;sealsRecv=1;ledgerSeals=1,20,0")
    $droppedEstimate = if ($mods.dropped) { 3 } else { 0 }
    $bCounters.Add("3.000,B,prepared=0;held=0;committedGroups=2;committedMembers=16;missing=0;unsealed=0;sealsRecv=2;ledgerSeals=2;off=0;splitFrames=0;overflowGroups=0;overflowMembers=0;splitMembers=0;templateDeferred=0,$settleRows,$droppedEstimate")
    Write-Text (Join-Path $Root 'A/birth-group.csv') $aBirth.ToArray()
    Write-Text (Join-Path $Root 'B/birth-group.csv') $bBirth.ToArray()
    Write-Text (Join-Path $Root 'A/birth-group-counters.csv') $aCounters.ToArray()
    Write-Text (Join-Path $Root 'B/birth-group-counters.csv') $bCounters.ToArray()
    if (-not $mods.noStall -and -not $mods.hostMissing) { Write-Text (Join-Path $Root 'A/stall-probe.csv') $aStall.ToArray() }
    if (-not $mods.noStall) { Write-Text (Join-Path $Root 'B/stall-probe.csv') $bStall.ToArray() }
    Write-Text (Join-Path $Root 'A/projectile-case-events.tsv') $aEvents.ToArray()
    Write-Text (Join-Path $Root 'B/projectile-case-events.tsv') $bEvents.ToArray()
    $nonCaseExtra = if ($mods.nonCase) { 3 } else { 0 }
    $caseJson = [ordered]@{ waveCount = $groups; sourceCreated = $count * $groups; uniqueWorldIds = $count * $groups + $nonCaseExtra; selfTestSynthetic = $true; peakCount = $count * $groups; p50Ms = 1.0; p95Ms = 2.0; p99Ms = 3.0; maximumMs = 4.0; framesOver50 = 0; framesOver100 = 0; gc0 = 0; count = $count }
    $caseText = $caseJson | ConvertTo-Json
    Write-Text (Join-Path $Root 'A/projectile-case.json') @($caseText)
    Write-Text (Join-Path $Root 'B/projectile-case.json') @($caseText)
}
function Invoke-SelfTest {
    param([string]$OutDir)
    $null = New-Item -ItemType Directory -Path $OutDir -Force
    $scenarios = @(
        @{ name = 'ring-green'; expect = 'PASS'; exit = 0; case = 'enemy-ring' },
        @{ name = 'wave'; expect = 'PASS'; exit = 0; case = 'birth-group-wave' },
        @{ name = 'events-filter'; expect = 'PASS'; exit = 0; case = 'enemy-ring' },
        @{ name = 'red-radius'; expect = 'FAIL'; exit = 1; case = 'enemy-ring' },
        @{ name = 'red-angle'; expect = 'FAIL'; exit = 1; case = 'enemy-ring' },
        @{ name = 'red-enabled'; expect = 'FAIL'; exit = 1; case = 'enemy-ring' },
        @{ name = 'red-missing'; expect = 'FAIL'; exit = 1; case = 'enemy-ring' },
        @{ name = 'red-split'; expect = 'FAIL'; exit = 1; case = 'enemy-ring' },
        @{ name = 'partial-no-stall'; expect = 'PARTIAL'; exit = 2; case = 'enemy-ring' },
        @{ name = 'dropped'; expect = 'PARTIAL'; exit = 2; case = 'enemy-ring' },
        @{ name = 'host-missing'; expect = 'PARTIAL'; exit = 2; case = 'enemy-ring' },
        @{ name = 'prepare-same-frame'; expect = 'PASS'; exit = 0; case = 'enemy-ring' },
        @{ name = 'frame-offset'; expect = 'PASS'; exit = 0; case = 'enemy-ring' }
    )
    $records = New-Object System.Collections.Generic.List[object]
    $failures = New-Object System.Collections.Generic.List[object]
    foreach ($scenario in $scenarios) {
      try {
        $root = Join-Path $OutDir ('inputs/' + $scenario.name)
        $null = New-Item -ItemType Directory -Path $root -Force
        New-SyntheticScenario $root $scenario.name
        $childOut = Join-Path $OutDir ('out-' + $scenario.name)
        $null = & $PW -NoProfile -File $PSCommandPath -Case $scenario.case -Count 8 -HostRun (Join-Path $root 'A') -ClientRun (Join-Path $root 'B') -Out $childOut
        $exitCode = $LASTEXITCODE
        $status = $null
        $partial = $null
        $resultPath = Join-Path $childOut 'analyzer-result.json'
        if (Test-Path -LiteralPath $resultPath) {
            $result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
            $status = $result.status
            $partial = $result.partial
        }
        $ok = ($exitCode -eq $scenario.exit) -and ($status -eq $scenario.expect) -and ($null -ne $partial)
        if ($scenario.expect -eq 'PARTIAL') { $ok = $ok -and ($partial -eq $true) }
        $records.Add([pscustomobject]@{ name = $scenario.name; expect = $scenario.expect; status = $status; exit = $exitCode; partial = $partial; ok = $ok })
        if (-not $ok) { $failures.Add($scenario.name) }
        if ($env:ETGM_SELFTEST_KEEP -ne '1') {
            if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
            if (Test-Path -LiteralPath $childOut) { Remove-Item -LiteralPath $childOut -Recurse -Force }
        }
      } catch {
        Write-Output ('SELFTEST-ERROR ' + $scenario.name + ': ' + $_.Exception.Message)
        Write-Output $_.ScriptStackTrace
        throw
      }
    }
    $summary = [ordered]@{ schema = 1; kind = 'selftest'; scenarios = $records; failures = $failures.ToArray(); ok = ($failures.Count -eq 0) }
    $summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $OutDir 'selftest-result.json') -Encoding utf8NoBOM
    $records | Format-Table -AutoSize | Out-String | Write-Output
    if ($failures.Count -gt 0) { exit 1 }
    exit 0
}
# dispatch
if ($SelfTest) {
    if ([string]::IsNullOrWhiteSpace($Out)) { throw 'SelfTest requires -Out.' }
    $Out = [IO.Path]::GetFullPath($Out)
    $buildRoot = (Join-Path (Split-Path -Parent $PSScriptRoot) 'build') + [IO.Path]::DirectorySeparatorChar
    if (-not $Out.StartsWith($buildRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a fresh build child.' }
    if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
    Invoke-SelfTest $Out
} else {
    if ([string]::IsNullOrWhiteSpace($HostRun) -or [string]::IsNullOrWhiteSpace($ClientRun)) { throw 'HostRun and ClientRun are required.' }
    if ([string]::IsNullOrWhiteSpace($Out)) { throw 'Out is required.' }
    $Out = [IO.Path]::GetFullPath($Out)
    $buildRoot = (Join-Path (Split-Path -Parent $PSScriptRoot) 'build') + [IO.Path]::DirectorySeparatorChar
    if (-not $Out.StartsWith($buildRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a fresh build child.' }
    if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
    try {
        $analysis = Invoke-Analysis -HostRoot $HostRun -ClientRoot $ClientRun -CaseName $Case -CaseCount $Count -OutDir $Out
    } catch {
        Write-Output ('ANALYZER-ERROR: ' + $_.Exception.Message)
        Write-Output $_.ScriptStackTrace
        throw
    }
    [pscustomobject]@{ status = $analysis.Result.status; partial = $analysis.Result.partial; checks = $analysis.Result.checks; failures = $analysis.Result.failures; uncovered = $analysis.Result.uncovered; out = $Out } | ConvertTo-Json -Depth 8
    exit $analysis.ExitCode
}
