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
    # #248c：轴3 注入 run 的产物（缺省从 HostRun/ClientRun 目录解析）。
    [string]$InjectionCsv,
    [string]$SealCsv,
    # #248c 轴4：Performance ON 臂的 run 根目录（可选）。
    [string]$PerformanceRun,
    # #248c 轴4：OFF 臂的 run 根目录（本轮 2-run 预算没有，留空即 UNCOVERED）。
    [string]$OffRun,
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
    # #248 轴4 P6：单帧提交窗口（Policy.cs:18 CommitWindowPerFrame），每帧 replica_created 峰值上界。
    commitWindowPerFrame = 128
    # #248c 轴3：注入放行延迟上限（SealDeadline 0.25 + 2 帧）与 catch-up 创建上界（plan §2.3）。
    faultCommitDelayLimitSec = 0.29
    catchupCreateLimitSec = 0.60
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
        Inject = Read-Delimited (Resolve-RunFile $root 'birth-group-inject.csv')
        Seal = Read-Delimited (Resolve-RunFile $root 'birth-group-seal.csv')
        Close = (Resolve-RunFile $root 'birth-group-close.json')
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
        # 第三类：receive+prepare、host native_destruction、client remove_received、无 commit（不是 destroyedAtBirth）。
        $vanishCase = @($groupCaseIds | Where-Object { $script:VanishBeforeCommitIds -contains [uint32]$_ -and -not $commitById.Contains($_) })
        $committedNonCase = @($group.NonCase | Where-Object { $commitById.ContainsKey($_) })
        $unaccounted = @($group.Members | Where-Object { -not $commitById.Contains($_) -and -not $destroyedAtBirthConfirmed.Contains($_) -and -not ($script:VanishBeforeCommitIds -contains [uint32]$_) })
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
        $script:GroupCaseAccounting[$group.Key] = [pscustomobject]@{ Expected = $groupCaseIds.Count; Committed = $committedCase.Count; Destroyed = $destroyedCase.Count; Vanished = $vanishCase.Count; Boundary = $isBoundaryGroup; Missing = $missingCase.Count; DestroyedIds = @($destroyedCase); VanishedIds = @($vanishCase) }
        if ($isBoundaryGroup) {
            $firstGroupBoundary = $true
            Add-Uncovered 'G0' 'UNCOVERED(first-group-boundary)' @{ groupKey = $group.Key; groupTotal = $group.Total; committedCase = $committedCase.Count; destroyedAtBirth = $destroyedCase.Count; vanishBeforeCommit = $vanishCase.Count; unaccounted = $unaccounted.Count }
        } elseif ($unaccounted.Count -gt 0) {
            $memberAccountOk = $false
            foreach ($idValue in $unaccounted) { $unaccountedIdsAll.Add($idValue) }
        }
        # accounting identity: committed + destroyedAtBirth + unaccounted == groupTotal
        $identity = $committedMembers.Count + $destroyedCase.Count + $vanishCase.Count + $unaccounted.Count
        if ($identity -ne $group.Total) {
            $memberAccountOk = $false
            Add-DetailRow 'G0' 'group-accounting' @{ groupKey = $group.Key; groupTotal = $group.Total; committed = $committedMembers.Count; destroyedAtBirth = $destroyedCase.Count; vanishBeforeCommit = $vanishCase.Count; unaccounted = $unaccounted.Count }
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
        # #248-b1：封口 CSV 在 Invoke-G0 之前已解析（$script:SealByKey），这里按组回填，与 G0-d 同口径；
        # 只有确实没有该组封口行时才记 UNCOVERED(seal-total-not-observed)，不把已解析输入继续列为缺口。
        $sealRowForGroup = $null
        if ($null -ne $script:SealByKey -and $script:SealByKey.ContainsKey($group.Key)) { $sealRowForGroup = $script:SealByKey[$group.Key] }
        $groupSummaries.Add([pscustomobject]@{
            key = $group.Key; waves = @($group.Waves); expected = $groupCaseIds.Count; total = $group.Total
            caseIds = $groupCaseIds.Count; committedAll = $committedMembers.Count
            committedCase = $committedCase.Count; committedNonCase = $committedNonCase.Count
            destroyedAtBirth = $destroyedCase.Count; vanishBeforeCommit = $vanishCase.Count; unaccounted = $unaccounted.Count
            nonCaseGrouped = @($group.NonCase); commitFrames = $commitFrames; chunks = $sizes
            sealTotal = if ($null -ne $sealRowForGroup) { [int]$sealRowForGroup.SealTotal } else { $null }
            sealTotalSource = if ($null -ne $sealRowForGroup) { 'birth-group-seal.csv(per-group)' } else { 'UNCOVERED(seal-total-not-observed)' }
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
        $script:BoundaryCommittedCount = 0
        $script:ExpectedCaseCommitted = 0
        $script:ExpectedCaseCommittedBreakdown = [pscustomobject]@{ source = 'G0-ledger(expected-destroyed-vanish)'; expected = 0; destroyed = 0; vanish = 0; expectedCommitted = 0; groups = @(); excludedInjected = 0 }
        $script:DestroyedAtBirthDetails = @()
        return
    }
    if ($null -eq $waveCount) {
        Add-Uncovered 'G0' 'UNCOVERED(wave-count-missing)' @{ reason = 'projectile-case.json waveCount missing' }
    } else {
        Add-Check 'G0' 'wave-count' ($caseGroupList.Count -eq $waveCount) @{ expected = $waveCount; actual = $caseGroupList.Count }
    }
    Add-Check 'G0' 'group-key-order' $keyOrderOk @{ keys = @($caseGroupList | ForEach-Object { $_.Key }) }
    # #248c：注入组（drop / reorder-beyond）的缺失是注入后果，不计入完整性 FAIL；单列 UNCOVERED + 证据。
    $injectedPartialKeys = @()
    if ($null -ne $script:InjectPlan) {
        foreach ($key in $script:InjectPlan.Order) {
            $variant = $script:InjectPlan.ByKey[$key].Variant
            if ($variant -eq 'drop-member' -or $variant -eq 'reorder-beyond') { $injectedPartialKeys += $key }
        }
    }
    if ($injectedPartialKeys.Count -gt 0) {
        $countOkExcluded = $true
        $accountOkExcluded = $true
        foreach ($summary in $groupSummaries) {
            if ($injectedPartialKeys -contains $summary.key) { continue }
            if (-not $summary.Boundary -and ($summary.committedCase + $summary.destroyedAtBirth + $summary.vanishBeforeCommit + $summary.unaccounted) -ne $summary.expected) { $countOkExcluded = $false }
            if (($summary.committedAll + $summary.destroyedAtBirth + $summary.vanishBeforeCommit + $summary.unaccounted) -ne $summary.total) { $accountOkExcluded = $false }
        }
        $countOk = $countOkExcluded
        $memberAccountOk = $accountOkExcluded
        $script:BoundaryGroups = $script:BoundaryGroups
        $script:InjectedPartialKeys = @($injectedPartialKeys)
        Add-Uncovered 'G0' 'UNCOVERED(ax3-injected-group-excluded)' @{ groupKeys = $injectedPartialKeys; note = 'drop/reorder-beyond completeness is judged by G6, not G0' }
        Add-Evidence 'G0' 'injected-groups-excluded' @{ groupKeys = $injectedPartialKeys }
    }
    Add-Check 'G0' 'group-member-accounting' $memberAccountOk @{ unaccounted = $unaccountedIdsAll.Count; sample = @($unaccountedIdsAll | Select-Object -First 8) }
    if (-not $memberAccountOk) { Add-Uncovered 'G0' 'UNCOVERED(group-member-unaccounted)' @{ unaccounted = $unaccountedIdsAll.Count; sample = @($unaccountedIdsAll | Select-Object -First 8) } }
    Add-Check 'G0' 'group-complete' $countOk @{ expectedPerGroup = $script:Ctx.Count; caseGroups = $caseGroupList.Count; firstGroupBoundary = $firstGroupBoundary }
    if (-not $countOk) { Add-Fail 'G0' 'FAIL_GROUP_INCOMPLETE' }
    # same-frame commit per group (only when the group has commits)
    $framesOk = $true
    $sameFrameExpected = 0
    $sameFrameJudged = 0
    foreach ($group in $caseGroupList) {
        # momus 1：注入组（w1/w4）原组 commit 与 catch-up commit 分属两帧，单帧判据只对干净组成立；w1/w4 由 G6 frameList 判。
        if ($injectedPartialKeys -contains $group.Key) { continue }
        $sameFrameExpected++
        if ($group.CommitFrames.Count -gt 0) { $sameFrameJudged++ }
        if ($group.CommitFrames.Count -gt 0 -and @($group.CommitFrames | Sort-Object -Unique).Count -ne 1) { $framesOk = $false }
    }
    # #248-b1：补 judged/expected/excludedInjected，避免"只看 groups 总数"掩盖被排除/无 commit 的组。
    Add-Check 'G0' 'same-frame-commit' $framesOk @{ groups = $caseGroupList.Count; judged = $sameFrameJudged; expected = $sameFrameExpected; excludedInjected = $injectedPartialKeys.Count }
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
        $hasSealRows = ($null -ne $script:SealByKey -and $script:SealByKey.Count -gt 0)
        if (-not $hasSealRows) {
            Add-Uncovered 'G0' 'UNCOVERED(seal-total-not-observed)' @{ reason = 'trace has no seal stage; counters expose seal counts only; send-row total is not a seal total'; perGroupSource = 'sealTotalSource in group-details' }
        }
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
        # momus 2：注入 run 会额外产生 catch-up 组（无封口）；按 B receive 行里"非原组 key 且 id 属于被扣/被丢集合"的 key 数给期望值。
        $expectedCatchupUnsealed = 0
        if ($null -ne $script:InjectPlan) {
            $suppressedSet = New-Object System.Collections.Generic.HashSet[uint32]
            foreach ($planKey in $script:InjectPlan.AppliedOrder) {
                foreach ($idValue in $script:InjectPlan.ByKey[$planKey].SuppressedIds) { $null = $suppressedSet.Add([uint32]$idValue) }
            }
            $catchupKeys = New-Object System.Collections.Generic.HashSet[uint32]
            foreach ($row in $B.BirthParsed.Rows) {
                if ($row.Stage -ne 'receive') { continue }
                $id32 = [uint32]$row.Id
                $key32 = [uint32]$row.GroupKey
                if ($caseGroupByKey.ContainsKey($key32)) { continue }
                if ($suppressedSet.Contains($id32)) { $null = $catchupKeys.Add($key32) }
            }
            $expectedCatchupUnsealed = $catchupKeys.Count
        }
        $script:ExpectedCatchupUnsealed = $expectedCatchupUnsealed
        $ok = ($unsealed -eq $expectedCatchupUnsealed) -and ($sealsRecv -gt 0) -and ($ledgerSeals -ge ($caseGroupList.Count - $boundaryGroups))
        Add-Check 'G0' 'seals-received' $ok @{ unsealed = $unsealed; expectedUnsealed = $expectedCatchupUnsealed; sealsRecv = $sealsRecv; ledgerSeals = $ledgerSeals; caseGroups = $caseGroupList.Count; boundaryGroups = $boundaryGroups }
    }
    $script:Created = $created
    $script:CaseGroups = $caseGroupList
    $script:IdToGroup = $idToGroup
    $script:GroupCenters = @{}
    $script:BoundaryCommittedCount = 0
    $committedCaseTotal = 0
    foreach ($key in $script:GroupCaseAccounting.Keys) { $committedCaseTotal += $script:GroupCaseAccounting[$key].Committed }
    $script:ExpectedCommittedMembers = $committedCaseTotal
    # #248-b1 G4/G7 期望口径（sisyphus 批准）：由 G0 账本推导 Σ(Expected − Destroyed − Vanish)，
    # 不按案例总数写死；destroyed/vanish 是账本里已由 G0 countOk 收口的分量，不是缺失 commit。
    $ledgerExpected = 0
    $ledgerDestroyed = 0
    $ledgerVanish = 0
    $ledgerGroups = New-Object System.Collections.Generic.List[object]
    foreach ($key in $script:GroupCaseAccounting.Keys) {
        $account = $script:GroupCaseAccounting[$key]
        $ledgerExpected += [int]$account.Expected
        $ledgerDestroyed += [int]$account.Destroyed
        $ledgerVanish += [int]$account.Vanished
        if (([int]$account.Destroyed -gt 0) -or ([int]$account.Vanished -gt 0)) {
            $ledgerGroups.Add([pscustomobject]@{ groupKey = $key; expected = [int]$account.Expected; destroyed = [int]$account.Destroyed; vanished = [int]$account.Vanished; destroyedIds = @($account.DestroyedIds); vanishedIds = @($account.VanishedIds) })
        }
    }
    $script:ExpectedCaseCommittedBreakdown = [pscustomobject]@{
        source = 'G0-ledger(expected-destroyed-vanish)'
        expected = $ledgerExpected
        destroyed = $ledgerDestroyed
        vanish = $ledgerVanish
        expectedCommitted = ($ledgerExpected - $ledgerDestroyed - $ledgerVanish)
        groups = $ledgerGroups
        excludedInjected = @($script:InjectedPartialKeys).Count
    }
    $script:ExpectedCaseCommitted = $ledgerExpected - $ledgerDestroyed - $ledgerVanish
    $script:DestroyedAtBirthDetails = $destroyedReport
    $script:BoundaryGroups = @($caseGroupList | Where-Object { $_.NonCase.Count -gt 0 -and $_.CommitFrames.Count -eq 0 }).Count
    # #248c G0-d/G6 复用面
    $script:SendGroups = $groups
    $script:SendGroupsById = $idToGroup
    $script:WaveCaseIds = $waveCaseIds
    $script:CaseIds = $caseIds
    $script:DuplicateCommits = $duplicateCommits
    $script:BCommittedIds = $bCommittedIds
    $script:DestroyedAtBirthConfirmed = $destroyedAtBirthConfirmed
    $script:CaseGroupByKey = $caseGroupByKey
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
    $displayTimeSpreadInjectedGroups = 0
    # #248-b1 G1 覆盖透明化：被排除的注入组必须显式记 UNCOVERED，不得静默跳过。
    $injectedGeometryGroups = 0
    $groupSummaries = New-Object System.Collections.Generic.List[object]
    foreach ($group in $script:CaseGroups) {
        # 注入组的 commit 分成原组/catch-up 两帧，几何与 displayTime 不具可比性；排除并单列 UNCOVERED。
        if ($null -ne $script:InjectedPartialKeys -and $script:InjectedPartialKeys -contains $group.Key) {
            $displayTimeSpreadInjectedGroups++
            $injectedGeometryGroups++
            continue
        }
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
    if ($injectedGeometryGroups -gt 0) {
        $judgedMembers = 0
        foreach ($summary in $groupSummaries) { if ($null -ne $summary.members) { $judgedMembers += [int]$summary.members } }
        Add-Uncovered 'G1' 'UNCOVERED(injected-groups-excluded)' @{ excluded = $injectedGeometryGroups; judged = $groupSummaries.Count; judgedMembers = $judgedMembers; note = 'drop/reorder-beyond groups split their commit frames; their geometry is judged by G6 and never silently skipped' }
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
    if ($displayTimeSpreadInjectedGroups -gt 0) {
        Add-Uncovered 'G1' 'UNCOVERED(displayTimeSpread-injected-groups)' @{ groups = $displayTimeSpreadInjectedGroups }
    }
    if ($displayTimeSamples -gt 0) {
        $spreadOk = ($displayTimeSpreadMax -le $script:Thresholds.displayTimeSpreadLimit)
        Add-Check 'G1' 'displayTimeSpread' $spreadOk @{ spread = $displayTimeSpreadMax; samples = $displayTimeSamples; limit = $script:Thresholds.displayTimeSpreadLimit; excludedInjectedGroups = $displayTimeSpreadInjectedGroups }
        if (-not $spreadOk) { Add-Fail 'G1' 'FAIL_GEOMETRY_DISPLAY_SPREAD' }
    } else {
        Add-Uncovered 'G1' 'UNCOVERED(displayTimeSpread-samples)' @{ excludedInjectedGroups = $displayTimeSpreadInjectedGroups }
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
    # #248-b1 native 三 FAIL 修复（triage 2.1）：per-frame radius 圆心来源计数。
    $radiusCenterGroup = 0
    $radiusFitFallback = 0
    $reversalClient = 0
    $reversalHost = 0
    $reversalComparable = $true
    $membersJudged = 0
    $memberUncovered = 0
    # #248-b1 G2 覆盖透明化：每个未被判定的成员都必须有归类，禁止 judged<members 而 uncovered=0。
    $excludedInjectedMembers = 0
    $noCommitRows = 0
    $notCreatedMembers = 0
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
        # 注入组成员被原组/catch-up 分割，轨迹几何不具可比性；排除（行为由 G6 判），避免假 FAIL。
        if ($null -ne $script:InjectedPartialKeys -and $script:IdToGroup.ContainsKey([uint32]$idValue) -and $script:InjectedPartialKeys -contains $script:IdToGroup[[uint32]$idValue]) { $excludedInjectedMembers++; continue }
        $commitRow = $null
        if ($commitById.ContainsKey($idValue)) { $commitRow = $commitById[$idValue] }
        if ($null -eq $commitRow) { $noCommitRows++; continue }
        if (-not $script:Created.ContainsKey($idValue)) { $notCreatedMembers++; continue }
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
        # per-frame radius (shape invariant)：圆心优先用 G1 已算的组圆心（$center = $script:GroupCenters[$groupKey]），
        # 只有无组圆心时才回退逐成员 Fit-Circle——短寿命/近静止成员的拟合会退化（圆心≈自身，半径≈0），
        # 产生假 FAIL（triage 2.1，成员 247 型）。detail 记 centerSource 汇总与 fitFallback 计数。
        $radiusCenter = $center
        if ($null -ne $radiusCenter) {
            $radiusCenterGroup++
        } else {
            $radiusFitFallback++
            $fit = Fit-Circle ([double[]]@($rows | ForEach-Object { $_.X })) ([double[]]@($rows | ForEach-Object { $_.Y }))
            if ($null -ne $fit) { $radiusCenter = @($fit.cx, $fit.cy) }
        }
        if ($null -ne $radiusCenter) {
            foreach ($row in $rows) {
                $dx = $row.X - $radiusCenter[0]; $dy = $row.Y - $radiusCenter[1]
                $r = [Math]::Sqrt($dx * $dx + $dy * $dy)
                if ([Math]::Abs($r - $script:Thresholds.radius) -gt $script:Thresholds.radiusTolerance) { $radiusViolations++ }
            }
        }
    }
    $coverageArray = $coverageValues.ToArray()
    $clientStepArray = $clientSteps.ToArray()
    $normalizedClientArray = $normalizedClient.ToArray()
    $normalizedHostArray = $normalizedHost.ToArray()
    $coverageMembers = $script:Created.Count
    $coverageExpected = $coverageMembers - $excludedInjectedMembers
    $coverageGap = (($membersJudged + $memberUncovered) -lt $coverageExpected)
    Add-Summary 'G2' 'coverage' @{ members = $coverageMembers; judged = $membersJudged; uncovered = $memberUncovered; excludedInjected = $excludedInjectedMembers; noCommitRows = $noCommitRows; notCreated = $notCreatedMembers; expectedJudgeable = $coverageExpected; p50 = (Get-Percentile $coverageArray 0.5); min = (Get-Percentile $coverageArray 0.0) }
    # #248-b1：未判定成员不得静默吞掉——uncovered>0 或 judged<members 都要显式记 coverage-missing。
    if ($memberUncovered -gt 0 -or $coverageGap) {
        Add-Uncovered 'G2' 'UNCOVERED(coverage-missing)' @{ members = $coverageMembers; judged = $membersJudged; uncovered = $memberUncovered; minCoverage = $script:Thresholds.stallCoverageMinimum; excludedInjected = $excludedInjectedMembers; noCommitRows = $noCommitRows; notCreated = $notCreatedMembers; coverageGap = $coverageGap; note = 'judged<members must never be reported as uncovered=0; excluded/no-commit/not-created members are listed here' }
    }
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
    Add-Check 'G2' 'per-frame-radius' $radiusOk @{ violations = $radiusViolations; tolerance = $script:Thresholds.radiusTolerance; centerSource = 'group(G1 GroupCenters)'; groupCenters = $radiusCenterGroup; fitFallback = $radiusFitFallback }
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
        # 注入组（drop/reorder-beyond）的缺失由 G6 的 suppressed 账判，不算普通 case 波缺员。
        if ($null -ne $script:InjectedPartialKeys -and $script:InjectedPartialKeys -contains $group.Key) { continue }
        if ($null -ne $script:GroupCaseAccounting -and $script:GroupCaseAccounting.ContainsKey($group.Key)) {
            $account = $script:GroupCaseAccounting[$group.Key]
            if (-not $account.Boundary -and ($account.Committed + $account.Destroyed + $account.Vanished) -ne $account.Expected) { $countOk = $false }
        } elseif ($countValue -ne $script:Ctx.Count) { $countOk = $false }
    }
    $observedIds = New-Object System.Collections.Generic.HashSet[uint32]
    if ($null -ne $eventsA) { foreach ($key in $eventsA.Keys) { $null = $observedIds.Add([uint32]$key) } }
    if ($null -ne $eventsB) { foreach ($key in $eventsB.Keys) { $null = $observedIds.Add([uint32]$key) } }
    # case json 的 uniqueWorldIds 只含 A 侧事件/世界弹丸；stall-probe 的 session 初始弹不是 case，只作证据（momus/minilead）。
    $stallOnlyIds = New-Object System.Collections.Generic.HashSet[uint32]
    if ($null -ne $B.StallParsed) { foreach ($key in $B.StallParsed.Keys) { if (-not $observedIds.Contains([uint32]$key)) { $null = $stallOnlyIds.Add([uint32]$key) } } }
    $nonCaseObservedIds = @()
    foreach ($idValue in $observedIds) { if (-not $created.ContainsKey($idValue)) { $nonCaseObservedIds += [uint32]$idValue } }
    Add-Evidence 'G4' 'stall-only-ids' @{ count = $stallOnlyIds.Count; sample = @($stallOnlyIds | Sort-Object | Select-Object -First 5); note = 'session initial projectiles seen only by stall-probe; not counted in case json uniqueWorldIds' }
    $nonCaseObserved = $nonCaseObservedIds.Count
    $nonCaseSample = @($nonCaseObservedIds | Sort-Object | Select-Object -First 5)
    $waveCountFromEvents = @($createdPerWave.Keys).Count
    # #248-b1 native 三 FAIL 修复（triage 2.2）：case-committed 只累加 A source_created 的 case id；
    # 组内边界非 case 成员（本 run id19，组 38954 sealTotal=49）单列 boundaryCommitted 证据，
    # 不从产品提交数里扣，也不把边界组算成 case 缺员。
    $caseCommittedMembers = 0
    $committedAllMembers = 0
    foreach ($key in $committedPerGroup.Keys) { $committedAllMembers += $committedPerGroup[$key] }
    $boundaryCommittedIds = New-Object System.Collections.Generic.List[uint32]
    foreach ($idValue in $commitById.Keys) {
        $id32 = [uint32]$idValue
        if ($created.ContainsKey($id32)) { $caseCommittedMembers++ } else { $boundaryCommittedIds.Add($id32) }
    }
    $boundaryCommittedDetail = @()
    foreach ($id32 in ($boundaryCommittedIds | Sort-Object)) {
        $boundaryGroup = if ($script:IdToGroup.ContainsKey([uint32]$id32)) { $script:IdToGroup[[uint32]$id32] } else { $null }
        $boundarySealTotal = $null
        if ($null -ne $boundaryGroup -and $null -ne $script:SealByKey -and $script:SealByKey.ContainsKey($boundaryGroup)) { $boundarySealTotal = [int]$script:SealByKey[$boundaryGroup].SealTotal }
        $boundaryCommittedDetail += [pscustomobject]@{ id = $id32; groupKey = $boundaryGroup; sealTotal = $boundarySealTotal }
    }
    $script:BoundaryCommittedCount = $boundaryCommittedIds.Count
    Add-Evidence 'G4' 'boundary-committed' @{ count = $boundaryCommittedIds.Count; ids = @($boundaryCommittedIds | Sort-Object); detail = $boundaryCommittedDetail; committedAllMembers = $committedAllMembers; caseCommittedMembers = $caseCommittedMembers; note = 'non-case boundary member(s) committed inside a case group; excluded from caseCommittedMembers and never judged as missing product commits' }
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
        # A 的 uniqueWorldIds 只统计宿主侧世界弹丸；B 还会看到敌方弹丸（非 case id）⇒ 用 [sourceCreated, sourceCreated+nonCaseObserved] 区间而非等值。
        if ($null -ne $uniqueWorldIds -and $null -ne $sourceCreated -and $uniqueWorldIds -lt $sourceCreated) { $jsonCountsOk = $false }
        if ($null -ne $uniqueWorldIds -and $null -ne $expectedUnique -and $uniqueWorldIds -gt $expectedUnique) { $jsonCountsOk = $false }
        if ($null -ne $waveCount -and $waveCount -ne $waveCountFromEvents) { $jsonCountsOk = $false }
        if ($null -ne $peakCount -and ($peakCount -lt $script:Ctx.Count -or $peakCount -gt $expectedCreated)) { $jsonCountsOk = $false }
        $expectedMembers = $script:Ctx.Count * $effectiveWaves
        # 期望由 G0 账本推导（sisyphus 批准）：Σ(Expected − Destroyed − Vanish)；不写死 240，也不软跳过。
        $expectedCommitted = if ($null -ne $script:ExpectedCaseCommitted) { [int]$script:ExpectedCaseCommitted } else { $expectedMembers }
        $memberCountOk = ($caseCommittedMembers -eq $expectedCommitted)
        $ledger = $script:ExpectedCaseCommittedBreakdown
        $destroyedDetail = @()
        # PS7 注意：@($generic List[object]) 会抛 "Argument types do not match"，直接 foreach / ToArray()。
        if ($null -ne $script:DestroyedAtBirthDetails) { foreach ($destroyedRow in $script:DestroyedAtBirthDetails) { $destroyedDetail += [pscustomobject]@{ id = $destroyedRow.id; created = $destroyedRow.created; destroyed = $destroyedRow.destroyed; delta = $destroyedRow.delta; terminal = $destroyedRow.terminal } } }
        Add-Evidence 'G4' 'case-committed-ledger' @{ expectedSource = 'G0-ledger(expected-destroyed-vanish)'; expectedMembers = $expectedMembers; ledgerExpected = [int]$ledger.expected; destroyed = [int]$ledger.destroyed; vanish = [int]$ledger.vanish; expectedCommitted = $expectedCommitted; caseCommittedMembers = $caseCommittedMembers; boundaryCommitted = $boundaryCommittedIds.Count; excludedInjected = [int]$ledger.excludedInjected; groups = $ledger.groups.ToArray(); destroyedDetails = $destroyedDetail; vanishIds = @($script:VanishBeforeCommitIds); note = 'destroyed/vanish are G0 ledger components (already judged complete by G0 countOk), not missing commits' }
        Add-Check 'G4' 'case-json-counts' $jsonCountsOk @{ expectedCreated = $expectedCreated; sourceCreated = $sourceCreated; nonCaseObserved = $nonCaseObserved; nonCaseSample = $nonCaseSample; observedIds = $observedIds.Count; caseIds = $created.Count; uniqueWorldIds = $uniqueWorldIds; expectedUnique = $expectedUnique; waveCount = $waveCount; peakCount = $peakCount }
        if ($null -ne $script:InjectPlan) {
            # C3：注入 run 的恒等式按"原组自身 commit 帧"归集；catch-up commit 单列，不并入原组。
            $receiveGroupById = @{}
            foreach ($row in $B.BirthParsed.Rows) { if ($row.Stage -eq 'receive') { if (-not $receiveGroupById.ContainsKey($row.Id)) { $receiveGroupById[$row.Id] = [uint32]$row.GroupKey } } }
            $originalCommits = 0
            $catchupCommits = 0
            foreach ($idValue in $commitById.Keys) {
                $id32 = [uint32]$idValue
                if (-not $created.ContainsKey($id32)) { continue }
                if (-not $receiveGroupById.ContainsKey($id32)) { continue }
                $key = $receiveGroupById[$id32]
                if ($script:CaseGroupByKey.ContainsKey($key)) { $originalCommits++ } else { $catchupCommits++ }
            }
            $suppressedCaseTotal = 0
            foreach ($key in $script:InjectPlan.Order) {
                $planEntry = $script:InjectPlan.ByKey[$key]
                foreach ($idValue in $planEntry.SuppressedIds) {
                    $id32 = [uint32]$idValue
                    if ($created.ContainsKey($id32) -and -not $script:DestroyedAtBirthConfirmed.Contains($id32)) { $suppressedCaseTotal++ }
                }
            }
            $committedWithoutReceive = 0
            foreach ($idValue in $commitById.Keys) {
                $id32 = [uint32]$idValue
                if (-not $created.ContainsKey($id32)) { continue }
                if (-not $receiveGroupById.ContainsKey($id32)) { $committedWithoutReceive++ }
            }
            # 第三类：client 已 receive+prepare、host 已 native_destruction、client 有 remove_received、但从未 commit（id56 型）。
            $preparedIds = New-Object System.Collections.Generic.HashSet[uint32]
            foreach ($row in $B.BirthParsed.Rows) { if ($row.Stage -eq 'prepare') { $null = $preparedIds.Add([uint32]$row.Id) } }
            $removedIds = New-Object System.Collections.Generic.HashSet[uint32]
            $destroyedOnHost = New-Object System.Collections.Generic.HashSet[uint32]
            if ($null -ne $eventsB) { foreach ($idValue in $eventsB.Keys) { foreach ($e in $eventsB[$idValue]) { if ($e.Stage -eq 'remove_received' -or $e.Stage -eq 'replica_expired') { $null = $removedIds.Add([uint32]$idValue); break } } } }
            if ($null -ne $eventsA) { foreach ($idValue in $eventsA.Keys) { foreach ($e in $eventsA[$idValue]) { if ($e.Stage -eq 'native_destruction') { $null = $destroyedOnHost.Add([uint32]$idValue); break } } } }
            $vanishBeforeCommitIds = @()
            foreach ($idValue in $created.Keys) {
                $id32 = [uint32]$idValue
                if ($commitById.ContainsKey($id32)) { continue }
                if (-not $receiveGroupById.ContainsKey($id32)) { continue }
                if (-not $preparedIds.Contains($id32)) { continue }
                if (-not $removedIds.Contains($id32)) { continue }
                if (-not $destroyedOnHost.Contains($id32)) { continue }
                $vanishBeforeCommitIds += $id32
            }
            $script:VanishBeforeCommitIds = $vanishBeforeCommitIds
            Add-Evidence 'G4' 'vanish-before-commit' @{ ids = @($vanishBeforeCommitIds | Sort-Object); count = $vanishBeforeCommitIds.Count; note = 'receive+prepare, host native_destruction, client remove_received, never committed' }
            if ($vanishBeforeCommitIds.Count -gt 0) {
                Add-Uncovered 'G4' 'UNCOVERED(vanish-before-commit-window)' @{ count = $vanishBeforeCommitIds.Count; note = 'no authored baseline for prepare->vanish window; counted in the commit identity, not failed' }
            }
            $destroyedTotal = $script:DestroyedAtBirthConfirmed.Count
            # 被丢/被扣的 id 会在 catch-up 组重新 receive（catchupCommits 已含），suppressed 只作信息，不重复计入。
            $identityTotal = $originalCommits + $catchupCommits + $committedWithoutReceive + $vanishBeforeCommitIds.Count + $destroyedTotal
            Add-Check 'G4' 'injected-commit-identity' ($identityTotal -eq $expectedMembers) @{ originalGroupCommits = $originalCommits; catchupCommits = $catchupCommits; committedWithoutReceive = $committedWithoutReceive; vanishBeforeCommit = $vanishBeforeCommitIds.Count; suppressedCaseIds = $suppressedCaseTotal; destroyedAtBirth = $destroyedTotal; total = $identityTotal; expected = $expectedMembers; rule = 'original-group commit frames only; catch-up commits separate; commits with no receive row are their own bucket (C3)' }
            if ($identityTotal -eq $expectedMembers) { $memberCountOk = $true }
        }
        Add-Check 'G4' 'case-committed-members' $memberCountOk @{ caseCommittedMembers = $caseCommittedMembers; expectedMembers = $expectedMembers; expectedCommitted = $expectedCommitted; expectedSource = 'G0-ledger(expected-destroyed-vanish)'; boundaryGroups = $script:BoundaryGroups; boundaryCommitted = $boundaryCommittedIds.Count; committedAllMembers = $committedAllMembers; missing = ($expectedCommitted - $caseCommittedMembers) }
    } else {
        $expectedMembers = $script:Ctx.Count * $waveCountFromEvents
        $expectedCommitted = if ($null -ne $script:ExpectedCaseCommitted) { [int]$script:ExpectedCaseCommitted } else { $expectedMembers }
        if ($caseCommittedMembers -ne $expectedCommitted) { $memberCountOk = $false }
        Add-Evidence 'G4' 'case-committed-ledger' @{ expectedSource = 'G0-ledger(expected-destroyed-vanish)'; expectedMembers = $expectedMembers; ledgerExpected = [int]$script:ExpectedCaseCommittedBreakdown.expected; destroyed = [int]$script:ExpectedCaseCommittedBreakdown.destroyed; vanish = [int]$script:ExpectedCaseCommittedBreakdown.vanish; expectedCommitted = $expectedCommitted; caseCommittedMembers = $caseCommittedMembers; boundaryCommitted = $boundaryCommittedIds.Count; groups = @($script:ExpectedCaseCommittedBreakdown.groups) }
        Add-Check 'G4' 'authored-counts' $countOk @{ createdPerWave = $createdPerWave; committedPerGroup = $committedPerGroup; nonCaseCaptured = $nonCaseCaptured }
        Add-Check 'G4' 'case-committed-members' $memberCountOk @{ caseCommittedMembers = $caseCommittedMembers; expectedMembers = $expectedMembers; expectedCommitted = $expectedCommitted; boundaryCommitted = $boundaryCommittedIds.Count; committedAllMembers = $committedAllMembers }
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
        # #248-b1（SelfTest）：默认合成场景不记 vanish-window，保持既有绿场景；vanish-sensitive
        # 场景通过 case json 的 vanishSensitive 标记显式要求该 limit 结论，避免把 limit 当 PASS。
        $syntheticVanish = ($null -ne $caseJson -and $null -ne $caseJson.PSObject.Properties['selfTestSynthetic'])
        $vanishLimitRequested = ($null -ne $caseJson -and $null -ne $caseJson.PSObject.Properties['vanishSensitive'])
        if (-not $syntheticVanish -or $vanishLimitRequested) {
            Add-Uncovered 'G4' 'UNCOVERED(vanish-window)' @{ reason = 'no authored baseline for the vanish window; distribution reported as evidence only'; samples = $clientVanishArray.Length }
        }
    } else {
        Add-Uncovered 'G4' 'UNCOVERED(vanish-missing)' @{ missing = $missingVanish; reason = 'no client remove_received/replica_expired and no stall row' }
    }
    # #248-b1 G4 敏感性：200/250/300ms 三档超限样本数，只作证据与 limit，不构成 PASS 依据。
    if ($visibleArray.Length -gt 0) {
        Add-Evidence 'G4' 'vanish-window-sensitivity' @{
            windowMs = @(200, 250, 300)
            over200Ms = @($visibleArray | Where-Object { $_ -gt 200.0 }).Count
            over250Ms = @($visibleArray | Where-Object { $_ -gt 250.0 }).Count
            over300Ms = @($visibleArray | Where-Object { $_ -gt 300.0 }).Count
            samples = $visibleArray.Length
            p50 = (Get-Percentile $visibleArray 0.5); p95 = (Get-Percentile $visibleArray 0.95)
            note = '250ms is the SealDeadline design assumption, not an authored baseline; sensitivity is evidence only (limit not pass)'
        }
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
        # momus 3：注入 run 的 missing/unsealed 期望值来自注入账本（被丢/被扣 member 数、catch-up 未封口组数），其余仍要求 0。
        $expectedSettle = @{ prepared = 0; held = 0; off = 0; missing = 0; unsealed = 0; splitFrames = 0; overflowGroups = 0; overflowMembers = 0; splitMembers = 0 }
        if ($null -ne $script:InjectPlan) {
            $suppressedTotal = 0
            foreach ($planKey in $script:InjectPlan.AppliedOrder) {
                $planEntry = $script:InjectPlan.ByKey[$planKey]
                if ($planEntry.Variant -ne 'drop-member' -and $planEntry.Variant -ne 'reorder-beyond') { continue }
                foreach ($idValue in $planEntry.SuppressedIds) {
                    if (-not $script:DestroyedAtBirthConfirmed.Contains([uint32]$idValue)) { $suppressedTotal++ }
                }
            }
            $expectedSettle['missing'] = $suppressedTotal
            $expectedSettle['unsealed'] = [int]$script:ExpectedCatchupUnsealed
        }
        $violations = @()
        foreach ($fieldName in $settleFields) {
            $value = ConvertTo-Number $map[$fieldName]
            if ($null -eq $value) { continue }
            $expectedValue = [double]$expectedSettle[$fieldName]
            if ($value -ne $expectedValue) { $violations += ($fieldName + '=' + $value + ' expected=' + $expectedValue) }
        }
        $settleOk = ($violations.Count -eq 0)
        Add-Check 'G5' 'settled-counters' $settleOk @{ seconds = $settleRow.Seconds; rows = $settleRow.Rows; violations = $violations; expectedMissing = $expectedSettle['missing']; expectedUnsealed = $expectedSettle['unsealed'] }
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

# ---- #248c 轴3/轴4 解析与判据（新增；旧 G0-G5 判据不改） ----

function Convert-InjectTable($table) {
    if ($null -eq $table) { return $null }
    $rows = New-Object System.Collections.Generic.List[object]
    foreach ($row in $table.Rows) {
        $rows.Add([pscustomobject]@{
            Role = [string](Get-PropertyValue $row 'role')
            Mode = [string](Get-PropertyValue $row 'mode')
            Frame = [int](ConvertTo-Number (Get-PropertyValue $row 'frame'))
            Seconds = ConvertTo-Number (Get-PropertyValue $row 'seconds')
            Action = [string](Get-PropertyValue $row 'action')
            GroupKey = [uint32](ConvertTo-Number (Get-PropertyValue $row 'groupKey'))
            Variant = [string](Get-PropertyValue $row 'variant')
            PacketSeq = [int](ConvertTo-Number (Get-PropertyValue $row 'packetSeq'))
            RecordCount = [int](ConvertTo-Number (Get-PropertyValue $row 'recordCount'))
            DelayMs = ConvertTo-Number (Get-PropertyValue $row 'delayMs')
            DueSeconds = ConvertTo-Number (Get-PropertyValue $row 'dueSeconds')
            SealSeen = [int](ConvertTo-Number (Get-PropertyValue $row 'sealSeen'))
            ReleaseFrame = ConvertTo-Number (Get-PropertyValue $row 'releaseFrame')
            ReleaseSeconds = ConvertTo-Number (Get-PropertyValue $row 'releaseSeconds')
            Delivered = [int](ConvertTo-Number (Get-PropertyValue $row 'delivered'))
            Applied = [int](ConvertTo-Number (Get-PropertyValue $row 'applied'))
            Error = [string](Get-PropertyValue $row 'error')
            Ids = [string](Get-PropertyValue $row 'ids')
        })
    }
    return $rows
}
function Convert-SealTable($table) {
    if ($null -eq $table) { return $null }
    $rows = New-Object System.Collections.Generic.List[object]
    foreach ($row in $table.Rows) {
        $rows.Add([pscustomobject]@{
            Frame = [int](ConvertTo-Number (Get-PropertyValue $row 'frame'))
            Seconds = ConvertTo-Number (Get-PropertyValue $row 'seconds')
            Role = [string](Get-PropertyValue $row 'role')
            GroupKey = [uint32](ConvertTo-Number (Get-PropertyValue $row 'groupKey'))
            SealTotal = [int](ConvertTo-Number (Get-PropertyValue $row 'sealTotal'))
            SealLength = [int](ConvertTo-Number (Get-PropertyValue $row 'sealLength'))
            Decoded = [int](ConvertTo-Number (Get-PropertyValue $row 'decoded'))
            Accepted = [int](ConvertTo-Number (Get-PropertyValue $row 'accepted'))
        })
    }
    return $rows
}
function Get-SealByKey($sealRows) {
    $map = @{}
    if ($null -eq $sealRows) { return $map }
    foreach ($row in $sealRows) {
        if ($row.GroupKey -eq 0) { continue }
        if (-not $map.ContainsKey($row.GroupKey)) { $map[$row.GroupKey] = $row }
    }
    return $map
}
function Get-InjectionPlan($injectRows) {
    if ($null -eq $injectRows -or $injectRows.Count -eq 0) { return $null }
    $order = New-Object System.Collections.Generic.List[uint32]
    $byKey = [ordered]@{}
    foreach ($row in $injectRows) {
        if ($row.GroupKey -eq 0) { continue }
        if (-not $byKey.Contains($row.GroupKey)) {
            $byKey[$row.GroupKey] = [pscustomobject]@{
                Key = $row.GroupKey; Variant = $row.Variant; ObserveFrame = $row.Frame
                Applied = 0; Delivered = 0; SuppressedRecords = 0
                ReleaseFrame = $null; ReleaseSeconds = $null; ReleaseAction = $null
                SealFrame = $null; SuppressedIds = (New-Object System.Collections.Generic.HashSet[uint32])
                HeldIds = (New-Object System.Collections.Generic.HashSet[uint32]); HeldRecords = 0
                Rows = (New-Object System.Collections.Generic.List[object])
            }
            $order.Add($row.GroupKey)
        }
        $entry = $byKey[$row.GroupKey]
        $entry.Rows.Add($row)
        if ($row.Variant -ne 'clean') { $entry.Variant = $row.Variant }
        if ($row.Applied -eq 1) { $entry.Applied = 1 }
        # B10：扣留包的元数据以 hold 行为准（packetSeq=2），drop/release 行沿用同一批 ids/count。
        if ($row.Action -eq 'hold') {
            $entry.HeldRecords = $row.RecordCount
            foreach ($token in ([string]$row.Ids -split ' ')) {
                if ([string]::IsNullOrWhiteSpace($token)) { continue }
                $parsed = 0u
                if ([uint32]::TryParse($token, [ref]$parsed)) { $null = $entry.HeldIds.Add($parsed) }
            }
        }
        if ($row.Action -eq 'release-seal' -or $row.Action -eq 'release-late' -or $row.Action -eq 'release-dup' -or $row.Action -eq 'release-dup-replay' -or $row.Action -eq 'release-window') {
            $entry.ReleaseAction = $row.Action
            if ($row.Delivered -eq 1) { $entry.Delivered = 1 }
            if ($null -ne $row.ReleaseFrame) { $entry.ReleaseFrame = [int]$row.ReleaseFrame }
            if ($null -ne $row.ReleaseSeconds) { $entry.ReleaseSeconds = $row.ReleaseSeconds }
        }
    }
    $appliedOrder = New-Object System.Collections.Generic.List[uint32]
    # metis E2 补正：以候选确认行为准（confirm-skip 之外），hold/release 行不算——非候选组也会先 hold 再 confirm-skip。
    $actedActions = @('confirm-clean', 'drop', 'confirm-dup', 'confirm-seal-release', 'confirm-late')
    foreach ($key in $order) {
        $entry = $byKey[$key]
        if ($entry.Variant -eq 'drop-member' -or $entry.Variant -eq 'reorder-beyond') {
            $entry.SuppressedRecords = $entry.HeldRecords
            foreach ($idValue in $entry.HeldIds) { $null = $entry.SuppressedIds.Add($idValue) }
        }
        # metis E2：候选扫描会记下大量 observe-only / confirm-skip 组；只有真正执行了变体动作的组参与 G6 判定。
        $acted = $false
        foreach ($row in $entry.Rows) { if ($actedActions -contains $row.Action) { $acted = $true; break } }
        $entry.Applied = if ($entry.Applied -eq 1 -or $entry.Delivered -eq 1 -or $acted) { 1 } else { 0 }
        if ($entry.Applied -eq 1) { $appliedOrder.Add($key) }
    }
    return [pscustomobject]@{ Order = $order; AppliedOrder = $appliedOrder; ByKey = $byKey }
}
function Read-FramesTable([string]$roleDir) {
    $path = Join-Path $roleDir 'projectile-case-frames.tsv'
    $table = Read-Delimited $path ([char]9)
    if ($null -eq $table) { $table = Read-Delimited $path ([char]9) }
    return $table
}


function Invoke-G0Seal {
    param($A, $B)
    $sealByKey = $script:SealByKey
    if ($null -eq $sealByKey -or $sealByKey.Count -eq 0) {
        Add-Uncovered 'G0' 'UNCOVERED(seal-csv-missing)' @{ reason = 'birth-group-seal.csv absent' }
        return
    }
    $captureByKey = @{}
    foreach ($row in $A.BirthParsed.Rows) {
        if ($row.Stage -ne 'capture') { continue }
        if (-not $captureByKey.ContainsKey($row.GroupKey)) { $captureByKey[$row.GroupKey] = New-Object System.Collections.Generic.HashSet[uint32] }
        $null = $captureByKey[$row.GroupKey].Add([uint32]$row.Id)
    }
    $receiveByKey = @{}
    foreach ($row in $B.BirthParsed.Rows) {
        if ($row.Stage -ne 'receive') { continue }
        if (-not $receiveByKey.ContainsKey($row.GroupKey)) { $receiveByKey[$row.GroupKey] = New-Object System.Collections.Generic.HashSet[uint32] }
        $null = $receiveByKey[$row.GroupKey].Add([uint32]$row.Id)
    }
    $destroyFrame = @{}
    $eventsA = Convert-EventTable $A.Events
    if ($null -ne $eventsA) {
        foreach ($idValue in $eventsA.Keys) {
            foreach ($event in $eventsA[$idValue]) { if ($event.Stage -eq 'native_destruction') { $destroyFrame[[uint32]$idValue] = [int]$event.Frame; break } }
        }
    }
    $eq1Ok = 0; $eq1Fail = 0; $eq2Fail = 0; $eq3Fail = 0; $eq3Uncovered = 0; $acceptedOk = $true
    $sealMissing = 0; $acceptedUnknown = 0
    $rows = New-Object System.Collections.Generic.List[object]
    foreach ($group in $script:CaseGroups) {
        $key = $group.Key
        $sealRow = if ($sealByKey.ContainsKey($key)) { $sealByKey[$key] } else { $null }
        $captureIds = if ($captureByKey.ContainsKey($key)) { $captureByKey[$key] } else { New-Object System.Collections.Generic.HashSet[uint32] }
        $receiveIds = if ($receiveByKey.ContainsKey($key)) { $receiveByKey[$key] } else { New-Object System.Collections.Generic.HashSet[uint32] }
        $sendIds = $group.Members
        $flushFrame = 0
        foreach ($row in $A.BirthParsed.Rows) {
            if ($row.Stage -ne 'send' -or $row.GroupKey -ne $key) { continue }
            if ($flushFrame -eq 0 -or $row.Frame -lt $flushFrame) { $flushFrame = $row.Frame }
        }
        $vanish = 0; $vanishUnconfirmed = 0
        foreach ($idValue in $captureIds) {
            if ($sendIds.Contains($idValue)) { continue }
            $vanish++
            if (-not $destroyFrame.ContainsKey($idValue)) { $vanishUnconfirmed++; continue }
            if ($flushFrame -gt 0 -and $destroyFrame[$idValue] -gt ($flushFrame + 2)) { $vanishUnconfirmed++ }
        }
        $sealTotal = if ($null -ne $sealRow) { [int]$sealRow.SealTotal } else { $null }
        $suppressed = 0
        if ($null -ne $script:InjectPlan -and $script:InjectPlan.ByKey.Contains($key)) {
            $planEntry = $script:InjectPlan.ByKey[$key]
            foreach ($idValue in $planEntry.SuppressedIds) { if ($sendIds.Contains($idValue)) { $suppressed++ } }
            if ($suppressed -eq 0 -and $planEntry.SuppressedRecords -gt 0) { $suppressed = [int]$planEntry.SuppressedRecords }
        }
        $expectedReceive = $sendIds.Count - $suppressed
        $receiveGap = $receiveIds.Count - $expectedReceive
        $eq2 = ($sendIds.Count -eq ($captureIds.Count - $vanish)) -and ($vanishUnconfirmed -eq 0)
        if ($null -eq $sealRow) { $sealMissing++ } elseif ($sealTotal -eq $captureIds.Count) { $eq1Ok++ } else { $eq1Fail++ }
        if (-not $eq2) { $eq2Fail++ }
        if ($receiveGap -gt 0) { $eq3Fail++ } elseif ($receiveGap -lt 0) { $eq3Uncovered++ }
        if ($null -ne $sealRow -and $sealRow.Decoded -eq 1) {
            if ($sealRow.Accepted -eq 0) { $acceptedOk = $false }
            elseif ($sealRow.Accepted -lt 0) { $acceptedUnknown++ }
        }
        $rows.Add([pscustomobject]@{
            groupKey = $key; waves = @($group.Waves); sealTotal = $sealTotal
            hostCaptureDistinct = $captureIds.Count; hostSendDistinct = $sendIds.Count
            vanishBeforeFlush = $vanish; vanishUnconfirmed = $vanishUnconfirmed
            clientReceiveDistinct = $receiveIds.Count; injectedSuppressed = $suppressed
            expectedReceive = $expectedReceive; receiveGap = $receiveGap
            decoded = ($null -ne $sealRow -and $sealRow.Decoded -eq 1)
            accepted = ($null -ne $sealRow -and $sealRow.Accepted -eq 1)
            sealTotalSource = 'birth-group-seal.csv(per-group)'
        })
    }
    Add-DetailRow 'G0' 'seal-equations' $rows
    Add-Check 'G0' 'seal-total-eq1' ($eq1Fail -eq 0) @{ groups = $rows.Count; ok = $eq1Ok; fail = $eq1Fail; missingSealRow = $sealMissing; equation = 'sealTotal == hostCaptureDistinct' }
    if ($sealMissing -gt 0) {
        Add-Uncovered 'G0' 'UNCOVERED(seal-total-not-observed)' @{ groups = $sealMissing; reason = 'no seal row captured for these groups; send-row total is not a seal total' }
    }
    Add-Check 'G0' 'host-swap-eq2' ($eq2Fail -eq 0) @{ fail = $eq2Fail; equation = 'hostSendDistinct == hostCaptureDistinct - vanishBeforeFlush(destroyed before flush+2)' }
    if ($eq3Fail -gt 0) { Add-Fail 'G0' 'FAIL_RECEIVE_SUPERSET' }
    Add-Check 'G0' 'client-receive-eq3' ($eq3Fail -eq 0) @{ fail = $eq3Fail; uncoveredReceiveGap = $eq3Uncovered; equation = 'clientReceiveDistinct == hostSendDistinct - injectedSuppressed' }
    if ($eq3Uncovered -gt 0) {
        Add-Uncovered 'G0' 'UNCOVERED(receive-gap)' @{ groups = $eq3Uncovered; reason = 'clean group receive < send and no injection suppressed it; tombstone skip is not derivable from existing artifacts' }
    }
    # momus 8（W1 sha 冻结，不改产品侧）：首条封口被拒时 counter-delta 判据会误记 accepted=1；用 counters sealsRej 做保守交叉校验。
    $sealsRej = $null
    if ($null -ne $B.Counters -and $B.Counters.Rows.Count -gt 0) {
        $lastCounterRow = $B.Counters.Rows[$B.Counters.Rows.Count - 1]
        $counterMap = Parse-Counters (Get-PropertyValue $lastCounterRow 'counters')
        $sealsRej = ConvertTo-Number $counterMap['sealsRej']
    }
    if ($null -ne $sealsRej -and $sealsRej -gt 0) {
        $acceptedRows = @($rows | Where-Object { $_.accepted -eq $true }).Count
        if ($acceptedRows -gt 0) {
            Add-Uncovered 'G0' 'UNCOVERED(seal-accepted-ambiguous)' @{ sealsRej = $sealsRej; acceptedRows = $acceptedRows; note = 'W1 accepted uses a counter delta; a first-seal rejection cannot be distinguished (W1 sha frozen this round)' }
        }
    }
    Add-Check 'G0' 'seal-accepted' $acceptedOk @{ unknown = $acceptedUnknown; sealsRej = $sealsRej; note = 'decoded seals must not be rejected by the product ledger (counter delta); unknown when the counter bridge is unavailable' }
    if ($acceptedUnknown -gt 0) {
        Add-Uncovered 'G0' 'UNCOVERED(seal-accepted-unknown)' @{ groups = $acceptedUnknown; reason = 'counter delta unavailable in this run; ledger acceptance not provable' }
    }
    Add-Evidence 'G0' 'seal-total-source' @{ file = 'birth-group-seal.csv'; groups = $rows.Count }
}

function Invoke-G6 {
    param($A, $B)
    $plan = $script:InjectPlan
    if ($null -eq $plan -or $plan.Order.Count -eq 0) {
        Add-Uncovered 'G6' 'UNCOVERED(ax3-no-inject-artifact)' @{ reason = 'birth-group-inject.csv absent' }
        return
    }
    $eventsA = Convert-EventTable $A.Events
    $eventsB = Convert-EventTable $B.Events
    $created = Get-CaseWaveIds $eventsA
    $waveIds = @{}
    foreach ($idValue in $created.Keys) {
        $wave = [int]$created[$idValue].Wave
        if (-not $waveIds.ContainsKey($wave)) { $waveIds[$wave] = New-Object System.Collections.Generic.HashSet[uint32] }
        $null = $waveIds[$wave].Add([uint32]$idValue)
    }
    $commitFrameById = @{}
    foreach ($row in $B.BirthParsed.Rows) { if ($row.Stage -eq 'commit') { if (-not $commitFrameById.ContainsKey($row.Id)) { $commitFrameById[$row.Id] = [int]$row.Frame } } }
    # #248d：每个 held id 的 commit 行数（dup 判据用计数，不用 commitFrame>releaseFrame）。
    $commitCountById = @{}
    foreach ($row in $B.BirthParsed.Rows) {
        if ($row.Stage -ne 'commit') { continue }
        if ($commitCountById.ContainsKey($row.Id)) { $commitCountById[$row.Id] = [int]$commitCountById[$row.Id] + 1 }
        else { $commitCountById[$row.Id] = 1 }
    }
    $receiveGroupById = @{}
    $receiveFrameById = @{}
    foreach ($row in $B.BirthParsed.Rows) {
        if ($row.Stage -ne 'receive') { continue }
        if (-not $receiveGroupById.ContainsKey($row.Id)) { $receiveGroupById[$row.Id] = [uint32]$row.GroupKey; $receiveFrameById[$row.Id] = [int]$row.Frame }
    }
    $createdFrameB = @{}
    if ($null -ne $eventsB) {
        foreach ($idValue in $eventsB.Keys) {
            foreach ($event in $eventsB[$idValue]) {
                if ($event.Stage -eq 'replica_created' -or $event.Stage -eq 'snapshot_received') {
                    $id32 = [uint32]$idValue
                    if (-not $createdFrameB.ContainsKey($id32) -or [int]$event.Frame -lt $createdFrameB[$id32]) { $createdFrameB[$id32] = [int]$event.Frame }
                }
            }
        }
    }
    $expectedVariants = @('clean', 'drop-member', 'dup-member', 'reorder-late', 'reorder-beyond')
    $index = 0
    $measured = 0; $passCount = 0; $cleanEquivalent = 0
    $variantRows = New-Object System.Collections.Generic.List[object]
    # metis E2：只判应用组（observe-only / confirm-skip 仅作证据）；候选扫描可能产生上百个 key。
    $appliedKeys = @($plan.AppliedOrder | Sort-Object)
    Add-Evidence 'G6' 'selection' @{ observedGroups = $plan.Order.Count; appliedGroups = $appliedKeys.Count; appliedKeys = $appliedKeys; skipped = ($plan.Order.Count - $appliedKeys.Count) }
    if ($appliedKeys.Count -gt 5) {
        Add-Uncovered 'G6' 'UNCOVERED(ax3-extra-applied-groups)' @{ appliedGroups = $appliedKeys.Count; judgedKeys = @($appliedKeys[0..4]); note = 'only the five lowest group keys are judged as w0..w4; extra applied groups stay evidence' }
        $appliedKeys = @($appliedKeys[0..4])
    }
    foreach ($key in $appliedKeys) {
        $entry = $plan.ByKey[$key]
        $variant = [string]$entry.Variant
        $expectedVariant = $expectedVariants[$index]
        if ($index -ge $expectedVariants.Count) { $expectedVariant = 'unexpected-extra-group' }
        # 记录实际 wave（采样顺序，不是产品判据）；确认序偏离只作 UNCOVERED 证据，不 FAIL。
        if ($variant -ne $expectedVariant) {
            Add-Uncovered 'G6' 'UNCOVERED(ax3-variant-order)' @{ groupKey = $key; variant = $variant; expectedByConfirmOrder = $expectedVariant }
        }
        $index++
        $groupWave = $null
        foreach ($wave in $waveIds.Keys) {
            $inside = 0
            foreach ($idValue in $waveIds[$wave]) { if ($script:SendGroups[$key].Members.Contains($idValue)) { $inside++ } }
            if ($inside -eq $waveIds[$wave].Count) { $groupWave = $wave }
        }
        if ($null -eq $groupWave) {
            Add-Uncovered 'G6' 'UNCOVERED(ax3-wave-mapping)' @{ groupKey = $key; variant = $variant }
            continue
        }
        $expectedWaveByVariant = @{ 'clean' = 0; 'drop-member' = 1; 'dup-member' = 2; 'reorder-late' = 3; 'reorder-beyond' = 4 }
        $expectedWave = $expectedWaveByVariant[$variant]
        if ($null -ne $expectedWave -and [int]$groupWave -ne [int]$expectedWave) {
            Add-Uncovered 'G6' 'UNCOVERED(ax3-wave-mapping)' @{ groupKey = $key; variant = $variant; wave = $groupWave; expectedWave = $expectedWave; note = 'variant landed on a different wave; wave order is sampling order, not a product criterion' }
        }
        $caseIds = $waveIds[$groupWave]
        $originalIds = @()
        foreach ($idValue in $caseIds) { if ($commitFrameById.ContainsKey($idValue) -and $receiveGroupById.ContainsKey($idValue) -and $receiveGroupById[$idValue] -eq $key) { $originalIds += [uint32]$idValue } }
        $frameList = @($originalIds | ForEach-Object { $commitFrameById[$_] } | Sort-Object -Unique)
        $expectedCase = $caseIds.Count
        # momus 4：w0 边界组可能含 destroyedAtBirth 的 case id；clean/w2/w3 的期望值要扣掉它。
        $destroyedInGroup = 0
        foreach ($idValue in $caseIds) { if ($script:DestroyedAtBirthConfirmed.Contains($idValue)) { $destroyedInGroup++ } }
        # 第三类：receive+prepare、host native_destruction、client remove_received、无 commit（w0 id56 型）。
        $vanishInGroup = 0
        if ($null -ne $script:VanishBeforeCommitIds) {
            $vanishSet = @($script:VanishBeforeCommitIds)
            foreach ($idValue in $caseIds) { if ($vanishSet -contains [uint32]$idValue) { $vanishInGroup++ } }
        }
        $suppressed = [int]$entry.SuppressedRecords
        $suppressedCase = 0
        foreach ($idValue in $entry.SuppressedIds) { if ($caseIds.Contains($idValue)) { $suppressedCase++ } }
        if ($suppressedCase -eq 0 -and $suppressed -gt 0) { $suppressedCase = [Math]::Min($suppressed, $expectedCase) }
        $missingIds = @($caseIds | Where-Object { -not $commitFrameById.ContainsKey($_) })
        # 未 commit 的 case id 若只有 1 个且 destroyedAtBirth 三条件未确认 ⇒ clean 等按"有界"判（不 FAIL）。
        $expectedForClean = $expectedCase - $destroyedInGroup - $vanishInGroup
        if ($variant -ne 'drop-member' -and $variant -ne 'reorder-beyond') {
            $unconfirmedDestroy = @($missingIds | Where-Object { -not $script:DestroyedAtBirthConfirmed.Contains($_) })
            if ($originalIds.Count -ne $expectedForClean -and $missingIds.Count -eq 1 -and $unconfirmedDestroy.Count -eq 1) {
                Add-Uncovered 'G6' 'UNCOVERED(destroyed-at-birth-unconfirmed)' @{ groupKey = $key; id = $unconfirmedDestroy[0]; note = 'one case id never committed and its destroy is unconfirmed; clean-equivalence judged as bounded' }
                $expectedForClean = $expectedForClean - 1
            }
        }
        $catchupFramesOk = $true; $catchupMissing = @()
        $limitFrame = if ($entry.ObserveFrame -gt 0) { $entry.ObserveFrame + [int]([Math]::Ceiling($script:Thresholds.catchupCreateLimitSec * 60.0)) } else { 0 }
        foreach ($idValue in $missingIds) {
            if ($script:DestroyedAtBirthConfirmed.Contains($idValue)) { continue }
            $createdAt = $null
            if ($createdFrameB.ContainsKey($idValue)) { $createdAt = $createdFrameB[$idValue] }
            elseif ($commitFrameById.ContainsKey($idValue)) { $createdAt = $commitFrameById[$idValue] }
            if ($null -eq $createdAt) { $catchupMissing += $idValue; continue }
            if ($limitFrame -gt 0 -and $createdAt -gt $limitFrame) { $catchupFramesOk = $false }
        }
        # momus 5：catch-up 成功后 missingIds 为空，上界必须按被扣/被丢 id 自身核（且必须落在非原组）。
        if ($variant -eq 'drop-member' -or $variant -eq 'reorder-beyond') {
            foreach ($idValue in @($entry.SuppressedIds)) {
                if ($script:DestroyedAtBirthConfirmed.Contains($idValue)) { continue }
                $createdAt = $null
                if ($createdFrameB.ContainsKey($idValue)) { $createdAt = $createdFrameB[$idValue] }
                elseif ($commitFrameById.ContainsKey($idValue)) { $createdAt = $commitFrameById[$idValue] }
                if ($null -eq $createdAt) { $catchupMissing += $idValue; continue }
                if ($limitFrame -gt 0 -and $createdAt -gt $limitFrame) { $catchupFramesOk = $false }
                if ($receiveGroupById.ContainsKey($idValue) -and $receiveGroupById[$idValue] -eq $key) { $catchupFramesOk = $false }
            }
        }
        # B12：拒旧判据——放行帧之后不得再出现该包的 receive/commit 行（产品按序号拒绝重放/迟到包）。
        $heldIds = @($entry.HeldIds)
        $replayViolations = 0
        if ($null -ne $entry.ReleaseFrame -and $heldIds.Count -gt 0) {
            foreach ($idValue in $heldIds) {
                if ($receiveFrameById.ContainsKey($idValue) -and $receiveFrameById[$idValue] -gt $entry.ReleaseFrame) { $replayViolations++ }
                # C7：catch-up commit 可以晚于 350ms 释放帧；复活只对 dup 用 commit 判（w4 用 receive + lateCreates）。
                if ($variant -eq 'dup-member' -and $commitCountById.ContainsKey($idValue) -and $commitCountById[$idValue] -gt 1) { $replayViolations++ }
            }
        }
        # momus 6：拒旧按"releaseFrame 后无新 receive/commit 的 held id 数"计（预期=held 数，真跑 ≈23），不是布尔。
        $productRejected = 0
        if ($entry.Delivered -eq 1 -and $heldIds.Count -gt 0) {
            foreach ($idValue in $heldIds) {
                $lateRecv = $receiveFrameById.ContainsKey($idValue) -and $receiveFrameById[$idValue] -gt $entry.ReleaseFrame
                # #248d：dup 的"迟到 commit"按 commit 行数>1 判（同帧释放时 commitFrame 不晚于 releaseFrame，
                # 旧判据把重放 commit 当"未迟到"⇒ productRejected 永远 < held 数，误报 dup-replay-revival）。
                # w4/其它变体保持 commitFrame>releaseFrame 的原判据。
                $lateCommit = if ($variant -eq 'dup-member') {
                    $commitCountById.ContainsKey($idValue) -and $commitCountById[$idValue] -gt 1
                } else {
                    $commitFrameById.ContainsKey($idValue) -and $commitFrameById[$idValue] -gt $entry.ReleaseFrame
                }
                if (-not $lateRecv -and -not $lateCommit) { $productRejected++ }
            }
        }
        $ok = $true; $codes = @()
        if ($variant -eq 'clean') {
            if ($originalIds.Count -ne $expectedForClean -or $frameList.Count -ne 1) { $ok = $false; $codes += 'clean-count-or-frame' }
            else { $cleanEquivalent++ }
        } elseif ($variant -eq 'drop-member') {
            if ($entry.Applied -ne 1) { $ok = $false; $codes += 'drop-not-applied' }
            if ($originalIds.Count -ne ($expectedCase - $suppressedCase)) { $ok = $false; $codes += 'drop-partial-count' }
            if ($frameList.Count -gt 1) { $ok = $false; $codes += 'drop-split-frame' }
            if ($catchupMissing.Count -gt 0) { $ok = $false; $codes += 'drop-no-catchup' }
            if (-not $catchupFramesOk) { $ok = $false; $codes += 'drop-catchup-beyond-0.60s' }
        } elseif ($variant -eq 'dup-member') {
            if ($entry.Delivered -ne 1 -and $null -eq $entry.ReleaseFrame) { $ok = $false; $codes += 'dup-not-delivered' }
            if ($originalIds.Count -ne $expectedForClean -or $frameList.Count -ne 1) { $ok = $false; $codes += 'dup-count-or-frame' }
            if ($script:DuplicateCommits -gt 0) { $ok = $false; $codes += 'dup-duplicate-commit' }
            if ($entry.Delivered -eq 1 -and $heldIds.Count -gt 0 -and $productRejected -lt $heldIds.Count) { $ok = $false; $codes += 'dup-replay-revival' }
            if ($entry.Delivered -eq 1 -and $entry.HeldRecords -le 0) { $ok = $false; $codes += 'dup-hold-unknown' }
            if ($ok) { $cleanEquivalent++ }
        } elseif ($variant -eq 'reorder-late') {
            $sealRow = if ($script:SealByKey.ContainsKey($key)) { $script:SealByKey[$key] } else { $null }
            if ($entry.Delivered -ne 1) { $ok = $false; $codes += 'late-not-delivered' }
            if ($null -eq $sealRow -or $null -eq $entry.ReleaseFrame -or $entry.ReleaseFrame -ne $sealRow.Frame) { $ok = $false; $codes += 'late-release-not-at-seal-frame' }
            if ($originalIds.Count -ne $expectedForClean -or $frameList.Count -ne 1) { $ok = $false; $codes += 'late-count-or-frame' }
            if ($ok) { $cleanEquivalent++ }
        } else {
            $sealRow = if ($script:SealByKey.ContainsKey($key)) { $script:SealByKey[$key] } else { $null }
            $distinguishable = ($entry.Delivered -eq 1 -and $null -ne $entry.ReleaseFrame -and $null -ne $sealRow -and $entry.ReleaseFrame -gt $sealRow.Frame)
            if (-not $distinguishable) {
                Add-Uncovered 'G6' 'UNCOVERED(ax3-reorder-beyond-indistinguishable)' @{ groupKey = $key; releaseFrame = $entry.ReleaseFrame; sealFrame = if ($null -ne $sealRow) { $sealRow.Frame } else { $null } }
                $codes += 'beyond-indistinguishable'
                $ok = $false
            } else {
                if ($originalIds.Count -ne ($expectedCase - $suppressedCase)) { $ok = $false; $codes += 'beyond-partial-count' }
                if ($frameList.Count -gt 1) { $ok = $false; $codes += 'beyond-split-frame' }
                if ($catchupMissing.Count -gt 0) { $ok = $false; $codes += 'beyond-no-catchup' }
                if (-not $catchupFramesOk) { $ok = $false; $codes += 'beyond-catchup-beyond-0.60s' }
                $lateCreates = @($missingIds | Where-Object { $createdFrameB.ContainsKey($_) -and $createdFrameB[$_] -gt $entry.ReleaseFrame })
                if ($lateCreates.Count -gt 0) { $ok = $false; $codes += 'beyond-late-create-after-release' }
                if ($heldIds.Count -gt 0 -and $productRejected -lt $heldIds.Count) { $ok = $false; $codes += 'beyond-replay-not-rejected' }
                Add-Uncovered 'G6' 'UNCOVERED(reorder-beyond-late-create-path)' @{ groupKey = $key; note = 'late-create path is unreachable in the product fallback; only drop+catch-up+stale-reject is judged' }
            }
        }
        if ($entry.Applied -ne 1 -and $variant -ne 'clean') { Add-Uncovered 'G6' ('UNCOVERED(ax3-' + $variant + '-not-applied)') @{ groupKey = $key } }
        if ($entry.ReleaseAction -eq 'release-window') {
            Add-Uncovered 'G6' 'UNCOVERED(ax3-not-confirmed)' @{ groupKey = $key; variant = $variant; note = 'held packet was released before packet 3 confirmed; variant not applied as designed' }
            $ok = $false
        }
        if ($ok) { $passCount++ } else { foreach ($code in $codes) { Add-Fail 'G6' ('FAIL_' + $code.ToUpperInvariant()) } }
        $measured++
        $variantRows.Add([pscustomobject]@{
            groupKey = $key; wave = $groupWave; variant = $variant; expectedVariant = $expectedVariant
            applied = $entry.Applied; delivered = $entry.Delivered; releaseFrame = $entry.ReleaseFrame
            observeFrame = $entry.ObserveFrame; expectedCase = $expectedCase; originalCommit = $originalIds.Count
            commitFrames = $frameList; suppressedRecords = $suppressed; suppressedCase = $suppressedCase
            heldRecords = $entry.HeldRecords; heldIds = $heldIds.Count; productRejected = $productRejected; replayViolations = $replayViolations
            releaseAction = $entry.ReleaseAction
            missing = $missingIds.Count
            catchupMissing = $catchupMissing.Count; catchupBeyondLimit = (-not $catchupFramesOk); ok = $ok; codes = $codes
        })
    }
    Add-DetailRow 'G6' 'injection-variants' $variantRows
    if ($measured -eq 5) {
        Add-Check 'G6' 'variants-measured' $true @{ measured = $measured; expected = 5 }
    } else {
        Add-Uncovered 'G6' 'UNCOVERED(ax3-selection-ambiguous)' @{ measured = $measured; expected = 5; note = 'confirmed candidate groups != 5 or wave mapping incomplete; four-variant judgement not fully covered by this run' }
    }
    # 未出现的计划变体单独记 UNCOVERED（诚实 PARTIAL），不冒充 4/4。
    # #248d：按「实际应用的变体集合」判缺失（变体可能在中间缺位，不再按 index 尾部切片）。
    $presentVariants = @()
    foreach ($appliedKey in $appliedKeys) { $presentVariants += [string]$plan.ByKey[$appliedKey].Variant }
    for ($vi = 0; $vi -lt 5; $vi++) {
        if ($presentVariants -contains $expectedVariants[$vi]) { continue }
        $missingVariant = $expectedVariants[$vi]
        Add-Uncovered 'G6' ('UNCOVERED(ax3-' + $missingVariant + '-not-applied)') @{ plannedSlot = ($vi + 1); measured = $measured; note = 'candidate selection did not reach this variant in this run' }
    }
    # 轴2 clean 证据：应用组的 clean 组 + 未被注入的 wave 组一起算（本次期望 1 + (5 - measured)）。
    if ($measured -lt 5 -and $null -ne $script:SendGroups) {
        $appliedKeySet = New-Object System.Collections.Generic.HashSet[uint32]
        foreach ($k in $appliedKeys) { $null = $appliedKeySet.Add([uint32]$k) }
        $uninjectedClean = 0
        $uninjectedGroups = 0
        $uninjectedDetail = New-Object System.Collections.Generic.List[object]
        foreach ($group in $script:CaseGroups) {
            if ($appliedKeySet.Contains([uint32]$group.Key)) { continue }
            if ($group.CommitFrames.Count -eq 0) { continue }
            $uninjectedGroups++
            $caseIdSet = New-Object System.Collections.Generic.HashSet[uint32]
            foreach ($idValue in $group.Members) { if ($waveIds.Count -gt 0) { $null = $caseIdSet.Add([uint32]$idValue) } }
            $committedHere = 0
            foreach ($idValue in $caseIdSet) {
                if (-not $commitFrameById.ContainsKey($idValue)) { continue }
                if ($receiveGroupById.ContainsKey($idValue) -and $receiveGroupById[$idValue] -ne $group.Key) { continue }
                $committedHere++
            }
            $frames = @($group.CommitFrames | Sort-Object -Unique)
            $destroyedHere = 0
            foreach ($idValue in $caseIdSet) { if ($script:DestroyedAtBirthConfirmed.Contains($idValue)) { $destroyedHere++ } }
            $expectedHere = $caseIdSet.Count - $destroyedHere
            $cleanHere = ($committedHere -eq $expectedHere) -and ($frames.Count -eq 1)
            if ($cleanHere) { $uninjectedClean++ }
            $uninjectedDetail.Add([pscustomobject]@{ groupKey = $group.Key; members = $caseIdSet.Count; committed = $committedHere; destroyedAtBirth = $destroyedHere; commitFrames = $frames; clean = $cleanHere })
        }
        # 期望 = 无丢失的应用组（clean/dup/late）+ 未被注入的 case 组数（本次 2 + 2 = 4）。
        $lossyApplied = 0
        foreach ($k in $appliedKeys) {
            $v = [string]$plan.ByKey[$k].Variant
            if ($v -eq 'drop-member' -or $v -eq 'reorder-beyond') { $lossyApplied++ }
        }
        $expectedClean = $appliedKeys.Count - $lossyApplied + $uninjectedGroups
        $totalClean = $cleanEquivalent + $uninjectedClean
        Add-Check 'G6' 'clean-equivalent-partial' ($totalClean -eq $expectedClean) @{ appliedClean = $cleanEquivalent; appliedGroups = $appliedKeys.Count; lossyApplied = $lossyApplied; uninjectedClean = $uninjectedClean; uninjectedGroups = $uninjectedGroups; total = $totalClean; expected = $expectedClean; uninjected = $uninjectedDetail.ToArray() }
        if ($totalClean -ne $expectedClean) { Add-Fail 'G6' 'FAIL_CLEAN_EQUIVALENCE' }
    }
    if ($measured -eq 5) {
        if ($script:BoundaryGroups -gt 0) {
            Add-Check 'G6' 'clean-equivalent-2of3-boundary' ($cleanEquivalent -ge 2) @{ cleanEquivalent = $cleanEquivalent; expected = 2; boundaryGroups = $script:BoundaryGroups }
            Add-Uncovered 'G6' 'UNCOVERED(first-group-boundary)' @{ boundaryGroups = $script:BoundaryGroups; note = 'w0 may be a boundary group with non-case members; 2/3 is the expected clean-equivalent result' }
        } else {
            Add-Check 'G6' 'clean-equivalent-3of3' ($cleanEquivalent -eq 3) @{ cleanEquivalent = $cleanEquivalent; expected = 3; note = 'w0/w2/w3 must stay clean-equivalent' }
        }
    }
    Add-Check 'G6' 'no-duplicate-or-revival' ($script:DuplicateCommits -eq 0) @{ duplicateCommits = $script:DuplicateCommits }
    Add-Summary 'G6' 'variant-pass' @{ pass = $passCount; measured = $measured }
}

function Get-FrameStats {
    param([double[]]$values)
    if ($null -eq $values -or $values.Length -eq 0) { return $null }
    return [pscustomobject]@{
        n = $values.Length
        p50 = Get-Percentile $values 0.50; p95 = Get-Percentile $values 0.95; p99 = Get-Percentile $values 0.99
        max = ($values | Measure-Object -Maximum).Maximum
        over50 = @($values | Where-Object { $_ -gt 50.0 }).Count
        over100 = @($values | Where-Object { $_ -gt 100.0 }).Count
        over150 = @($values | Where-Object { $_ -gt 150.0 }).Count
    }
}
function Get-FrameArm {
    param([string]$RunRoot)
    if ([string]::IsNullOrWhiteSpace($RunRoot)) { return $null }
    # run 根可能是 runner 输出根或其中的 native 子目录；两种布局都支持。
    $nativeRoot = $RunRoot
    if (-not (Test-Path -LiteralPath (Join-Path $RunRoot 'A'))) {
        $candidate = Join-Path $RunRoot 'native'
        if (Test-Path -LiteralPath (Join-Path $candidate 'A')) { $nativeRoot = $candidate }
    }
    $roles = [ordered]@{}
    $pooled = New-Object System.Collections.Generic.List[double]
    $totalRows = 0
    $frameTimesRows = 0
    $gcFrames = 0
    foreach ($role in @('A', 'B')) {
        $table = Read-FramesTable (Join-Path $nativeRoot $role)
        $ms = New-Object System.Collections.Generic.List[double]
        $roleGc = 0
        if ($null -ne $table) {
            foreach ($row in $table.Rows) {
                $frameMs = ConvertTo-Number (Get-PropertyValue $row 'frameMs')
                if ($null -ne $frameMs) { $ms.Add([double]$frameMs) }
                $gc0 = ConvertTo-Number (Get-PropertyValue $row 'gc0')
                $startGc0 = ConvertTo-Number (Get-PropertyValue $row 'startGc0')
                if ($null -ne $gc0 -and $null -ne $startGc0 -and ($gc0 - $startGc0) -gt 0) { $roleGc++ }
            }
        }
        foreach ($value in $ms) { $pooled.Add($value) }
        # frame-times.tsv 是 -FrameTiming 全表收据；header-only 时 dataRows=0，不影响 projectile-case-frames.tsv 的 P5。
        $timesPath = Join-Path (Join-Path $nativeRoot $role) 'frame-times.tsv'
        $timesRows = 0
        if (Test-Path -LiteralPath $timesPath) { $timesRows = [Math]::Max(0, @([IO.File]::ReadAllLines($timesPath)).Count - 1) }
        $roles[$role] = [pscustomobject]@{ role = $role; rows = $ms.Count; gcFrames = $roleGc; frameTimesRows = $timesRows; values = $ms.ToArray() }
        $totalRows += $ms.Count
        $frameTimesRows += $timesRows
        $gcFrames += $roleGc
    }
    return [pscustomobject]@{ root = $nativeRoot; roles = $roles; dataRows = $totalRows; frameTimesRows = $frameTimesRows; gcFrames = $gcFrames; pooled = (Get-FrameStats $pooled.ToArray()) }
}
function Invoke-G7 {
    param([string]$PerformanceRun, [string]$OffRun)
    $on = Get-FrameArm $PerformanceRun
    $off = Get-FrameArm $OffRun
    if ($null -eq $on -and $null -eq $off) {
        Add-Uncovered 'G7' 'UNCOVERED(no-perf-arm)' @{ reason = 'no Performance/Off run supplied for this evidence round' }
        return
    }
    $armRecords = [ordered]@{}
    foreach ($armEntry in @(@{ name = 'on'; arm = $on }, @{ name = 'off'; arm = $off })) {
        if ($null -eq $armEntry.arm) { continue }
        $arm = $armEntry.arm
        # 结果只存聚合与源文件身份；逐帧 frameMs 原始值留在 projectile-case-frames.tsv（按 SHA256 绑定）。
        $roleSummary = [ordered]@{}
        foreach ($roleName in @('A', 'B')) {
            $roleRecord = $arm.roles[$roleName]
            $roleSummary[$roleName] = [ordered]@{
                rows = $roleRecord.rows; gcFrames = $roleRecord.gcFrames; frameTimesRows = $roleRecord.frameTimesRows
                frames = Join-Path (Join-Path $arm.root $roleName) 'projectile-case-frames.tsv'
                framesSha256 = (Get-FileSha256 (Join-Path (Join-Path $arm.root $roleName) 'projectile-case-frames.tsv'))
            }
        }
        $armRecords[$armEntry.name] = [ordered]@{ root = $arm.root; dataRows = $arm.dataRows; frameTimesRows = $arm.frameTimesRows; gcFrames = $arm.gcFrames; roles = $roleSummary; pooled = $arm.pooled }
        if ($arm.dataRows -eq 0) {
            # #248-b1（momus 复核）：P5 主源是 projectile-case-frames.tsv；frame-times.tsv header-only
            # 只是 -FrameTiming 收据缺口，不能据此说 P5 不可复算。两源都无数据行才记 no-frame-timing。
            Add-Uncovered 'G7' 'UNCOVERED(no-frame-timing)' @{ arm = $armEntry.name; dataRows = 0; frameTimesRows = $arm.frameTimesRows; root = $arm.root; reason = 'projectile-case-frames.tsv has no data rows for this arm; P5 cannot be recomputed from either source' }
        } else {
            foreach ($role in @('A', 'B')) {
                $roleRecord = $arm.roles[$role]
                if ($roleRecord.rows -gt 0) { Add-Check 'G7' ('frames-present-' + $armEntry.name + '-' + $role) $true @{ rows = $roleRecord.rows; frameTimesRows = $roleRecord.frameTimesRows } }
            }
        }
    }
    Add-DetailRow 'G7' 'case-frame-percentiles' $armRecords
    Add-Evidence 'G7' 'frame-times-receipt' @{ on = $(if ($null -ne $on) { $on.frameTimesRows } else { $null }); off = $(if ($null -ne $off) { $off.frameTimesRows } else { $null }); note = 'frame-times.tsv is the -FrameTiming full table receipt; P5 percentiles use projectile-case-frames.tsv (frameMs per frame)' }
    # P5 ON/OFF（addendum A1 书面阈值）：p95 ≤ OFF×1.10、>100ms 帧数 ≤ OFF+1、GC 同帧差 ≤1。
    if ($null -ne $on -and $null -ne $off -and $on.dataRows -gt 0 -and $off.dataRows -gt 0) {
        $onStats = $on.pooled
        $offStats = $off.pooled
        $p95Limit = $offStats.p95 * 1.10
        $p95Ok = ($onStats.p95 -le ($p95Limit + 0.0001))
        $over100Ok = ($onStats.over100 -le ($offStats.over100 + 1))
        $gcOk = ([Math]::Abs($on.gcFrames - $off.gcFrames) -le 1)
        # addendum A1：超阈记 UNCOVERED(threshold-exceeded)，不是 FAIL；三条比较作为 evidence 记录实测。
        Add-Evidence 'G7' 'p5-p95-on-vs-off' @{ on = $onStats.p95; off = $offStats.p95; limit = $p95Limit; limitFactor = 1.10; withinLimit = $p95Ok }
        Add-Evidence 'G7' 'p5-over100-on-vs-off' @{ on = $onStats.over100; off = $offStats.over100; limit = ($offStats.over100 + 1); allowance = 1; withinLimit = $over100Ok }
        Add-Evidence 'G7' 'p5-gc-same-frame-delta' @{ on = $on.gcFrames; off = $off.gcFrames; allowance = 1; withinLimit = $gcOk }
        $limitOk = ($p95Ok -and $over100Ok -and $gcOk)
        Add-Evidence 'G7' 'p5-conclusion' @{ conclusion = 'limit not pass'; withinLimit = $limitOk; threshold = 'p95<=OFF*1.10; over100<=OFF+1; |gcOn-gcOff|<=1'; note = 'bounded comparison accepted as a limit only, never as an acceptance PASS' }
        if (-not $limitOk) {
            Add-Uncovered 'G7' 'UNCOVERED(threshold-exceeded)' @{
                negatives = @(
                    ('p95 on=' + $onStats.p95 + ' off=' + $offStats.p95 + ' limit=' + $p95Limit),
                    ('over100 on=' + $onStats.over100 + ' off=' + $offStats.over100 + ' limit=' + ($offStats.over100 + 1)),
                    ('gcFrames on=' + $on.gcFrames + ' off=' + $off.gcFrames + ' limit=1'))
                onRoot = $on.root; offRoot = $off.root
                note = 'keep the raw projectile-case-frames.tsv of both arms as negative evidence; conclusion stays limit not pass'
            }
        }
    } elseif ($null -ne $on -and $null -eq $off) {
        Add-Uncovered 'G7' 'UNCOVERED(no-off-arm)' @{ reason = 'ON/OFF must be separate processes; this round has no OFF run (birthGroupOff is process-static)'; onRoot = $on.root }
    } elseif ($null -eq $on) {
        Add-Uncovered 'G7' 'UNCOVERED(no-perf-arm)' @{ reason = 'an OFF run was supplied without an ON run'; offRoot = $off.root }
    }
    # case shape（ON 优先，OFF 兜底）
    $armCaseJson = $null
    $armCasePath = $null
    foreach ($candidateArm in @($on, $off)) {
        if ($null -eq $candidateArm) { continue }
        $candidatePath = Join-Path $candidateArm.root 'A/projectile-case.json'
        if (Test-Path -LiteralPath $candidatePath) { $armCasePath = $candidatePath; break }
    }
    if ($null -ne $armCasePath) { $armCaseJson = Get-Content -LiteralPath $armCasePath -Raw | ConvertFrom-Json }
    # perf 臂必须与 M1 主 run 同形：expected waves 取主 run 的 case 组数（真实窗=5），不再写死 5。
    $mainWaves = if ($null -ne $script:CaseGroups -and $script:CaseGroups.Count -gt 0) { [int]$script:CaseGroups.Count } else { 5 }
    $expectedWaves = $mainWaves
    if ($null -ne $armCaseJson) {
        $waveCount = ConvertTo-Number $armCaseJson.waveCount
        $sourceCreated = ConvertTo-Number $armCaseJson.sourceCreated
        $requestedTotal = ConvertTo-Number $armCaseJson.requestedTotal
        if ($null -eq $requestedTotal) { $requestedTotal = ConvertTo-Number $armCaseJson.requestedMembers }
        if ($null -eq $waveCount -or $null -eq $sourceCreated -or $null -eq $requestedTotal) {
            Add-Uncovered 'G7' 'UNCOVERED(perf-arm-case-shape)' @{ waveCount = $waveCount; sourceCreated = $sourceCreated; requestedTotal = $requestedTotal; reason = 'case json lacks waveCount/sourceCreated/requestedTotal' }
        } else {
            $expectedWaves = [int]$waveCount
            $expectedTotal = $script:Ctx.Count * $expectedWaves
            $shapeOk = ([int]$waveCount -eq $mainWaves) -and ([int]$sourceCreated -eq [int]$requestedTotal) -and ([int]$requestedTotal -eq $expectedTotal)
            Add-Check 'G7' 'perf-arm-case-shape' $shapeOk @{ waveCount = $waveCount; expectedWaves = $mainWaves; sourceCreated = $sourceCreated; requestedTotal = $requestedTotal; expectedTotal = $expectedTotal }
            if (-not $shapeOk) { Add-Fail 'G7' 'FAIL_PERF_ARM_CASE_SHAPE' }
        }
    } else {
        Add-Uncovered 'G7' 'UNCOVERED(perf-arm-case-json)' @{ reason = 'A/projectile-case.json missing in the Performance arm' }
    }
    # P6 创建/队列指标（ON 臂）：close.json counters + A source_created；B replica_created 仅当该臂真有行。
    if ($null -ne $on) {
        $expectedTotal = $script:Ctx.Count * $expectedWaves
        $closePath = Join-Path $on.root 'B/birth-group-close.json'
        $counters = $null
        if (Test-Path -LiteralPath $closePath) {
            try { $closeJson = Get-Content -LiteralPath $closePath -Raw | ConvertFrom-Json; $counters = Parse-Counters ([string]$closeJson.counters) } catch { $counters = $null }
        }
        if ($null -eq $counters -or $counters.Count -eq 0) {
            Add-Uncovered 'G7' 'UNCOVERED(creation-metrics-missing)' @{ reason = 'ON B birth-group-close.json missing or counters unparsable'; path = $closePath }
        } else {
            $settleFields = @('missing', 'unsealed', 'overflowGroups', 'prepared', 'held', 'splitMembers', 'splitFrames')
            $violations = @()
            foreach ($fieldName in $settleFields) {
                $value = ConvertTo-Number $counters[$fieldName]
                if ($null -eq $value) { continue }
                if ($value -ne 0) { $violations += ($fieldName + '=' + $value + ' expected=0') }
            }
            # #248-b1 native 三 FAIL 修复（triage 2.3）：committed 期望按 case-only 计。
            # 首选 ON B birth-group.csv commit 行按 case id 过滤；Performance profile 实测不写该表，
            # 此时回退到同窗 M1 trace 已算的边界非 case commit 数（G4 写入 $script:BoundaryCommittedCount），
            # 用 counters - boundary 得 case-only。counters.committedMembers 一律只作 evidence。
            $committedMembers = ConvertTo-Number $counters['committedMembers']
            $caseCommitted = $null
            $committedAll = $null
            $boundaryCommitted = $null
            $committedSource = 'counters-only'
            # 期望由 G0 账本推导（sisyphus 批准）：Σ(Expected − Destroyed − Vanish)；与 G4 同一来源，不写死比值。
            $expectedCommitted = if ($null -ne $script:ExpectedCaseCommitted) { [int]$script:ExpectedCaseCommitted } else { $expectedTotal }
            $onBirthPath = Join-Path $on.root 'B/birth-group.csv'
            if (Test-Path -LiteralPath $onBirthPath) {
                $onBirth = Read-Delimited $onBirthPath ','
                if ($null -ne $onBirth) {
                    $caseCommitIds = New-Object System.Collections.Generic.HashSet[uint32]
                    $allCommitIds = New-Object System.Collections.Generic.HashSet[uint32]
                    foreach ($row in $onBirth.Rows) {
                        if ([string](Get-PropertyValue $row 'stage') -ne 'commit') { continue }
                        $idValue = ConvertTo-Number (Get-PropertyValue $row 'id')
                        if ($null -eq $idValue) { continue }
                        $null = $allCommitIds.Add([uint32]$idValue)
                        if ($script:Created.ContainsKey([uint32]$idValue)) { $null = $caseCommitIds.Add([uint32]$idValue) }
                    }
                    if ($allCommitIds.Count -gt 0) {
                        $caseCommitted = $caseCommitIds.Count
                        $committedAll = $allCommitIds.Count
                        $boundaryCommitted = $allCommitIds.Count - $caseCommitIds.Count
                        $committedSource = 'on-birth-group-csv'
                    }
                }
            }
            if ($null -eq $caseCommitted -and $null -ne $committedMembers -and $null -ne $script:BoundaryCommittedCount) {
                $boundaryCommitted = [int]$script:BoundaryCommittedCount
                $caseCommitted = [int]$committedMembers - $boundaryCommitted
                $committedSource = 'counters-minus-m1-trace-boundary'
            }
            if ($null -ne $caseCommitted) {
                if ($caseCommitted -ne $expectedCommitted) { $violations += ('caseCommitted=' + $caseCommitted + ' expected=' + $expectedCommitted + ' expectedSource=G0-ledger(expected-destroyed-vanish) source=' + $committedSource) }
            } elseif ($null -ne $committedMembers) {
                # 严格回退（Lead 确认）：既无 ON B csv、又无同窗 M1 边界数可用时，不拿 counters 硬算 case 期望，
                # 记 UNCOVERED(p6-case-denominator-missing) 交复核；counters 比较只进 evidence/记录。
                $committedSource = 'counters-only'
                Add-Uncovered 'G7' 'UNCOVERED(p6-case-denominator-missing)' @{ reason = 'ON B birth-group.csv absent and BoundaryCommittedCount unavailable; case-only committed denominator not observable'; countersCommittedMembers = $committedMembers; expectedTotal = $expectedTotal; expectedCommitted = $expectedCommitted; source = 'counters-only' }
                if ($committedMembers -ne $expectedCommitted) { $violations += ('committedMembers=' + $committedMembers + ' expected=' + $expectedCommitted + ' source=counters-only') }
            }
            Add-Evidence 'G7' 'p6-committed-denominators' @{ countersCommittedMembers = $committedMembers; caseCommitted = $caseCommitted; committedAll = $committedAll; boundaryCommitted = $boundaryCommitted; expectedTotal = $expectedTotal; expectedCommitted = $expectedCommitted; source = $committedSource; note = 'counters.committedMembers is evidence only; non-case boundary commit(s) from the same-window M1 trace are single-listed' }
            Add-Evidence 'G7' 'p6-expected-ledger' @{ expectedSource = 'G0-ledger(expected-destroyed-vanish)'; ledgerExpected = [int]$script:ExpectedCaseCommittedBreakdown.expected; destroyed = [int]$script:ExpectedCaseCommittedBreakdown.destroyed; vanish = [int]$script:ExpectedCaseCommittedBreakdown.vanish; expectedCommitted = $expectedCommitted; expectedTotal = $expectedTotal; countersCommittedMembers = $committedMembers; caseCommitted = $caseCommitted; boundaryCommitted = $boundaryCommitted; groups = $script:ExpectedCaseCommittedBreakdown.groups.ToArray(); destroyedDetails = @($script:DestroyedAtBirthDetails | ForEach-Object { [pscustomobject]@{ id = $_.id; created = $_.created; destroyed = $_.destroyed; delta = $_.delta; terminal = $_.terminal } }); vanishIds = @($script:VanishBeforeCommitIds) }
            $settleOk = ($violations.Count -eq 0)
            Add-Check 'G7' 'p6-settle-counters' $settleOk @{ caseCommitted = $caseCommitted; countersCommittedMembers = $committedMembers; boundaryCommitted = $boundaryCommitted; expectedCommitted = $expectedCommitted; expectedTotal = $expectedTotal; expectedSource = 'G0-ledger(expected-destroyed-vanish)'; source = $committedSource; violations = $violations; fields = $settleFields; off = (ConvertTo-Number $counters['off']) }
            if (-not $settleOk) { Add-Fail 'G7' 'FAIL_PERF_ARM_SETTLE' }
        }
        $onEventsPath = Join-Path $on.root 'A/projectile-case-events.tsv'
        $onEvents = Read-Delimited $onEventsPath ([char]9)
        $sourceIds = New-Object System.Collections.Generic.HashSet[uint32]
        $sourceFrames = @{}
        if ($null -ne $onEvents) {
            foreach ($row in $onEvents.Rows) {
                if ([string](Get-PropertyValue $row 'stage') -ne 'source_created') { continue }
                $idValue = ConvertTo-Number (Get-PropertyValue $row 'id')
                if ($null -eq $idValue) { continue }
                $null = $sourceIds.Add([uint32]$idValue)
                $frameValue = ConvertTo-Number (Get-PropertyValue $row 'frame')
                if ($null -ne $frameValue) {
                    $frameKey = [string][int]$frameValue
                    if (-not $sourceFrames.ContainsKey($frameKey)) { $sourceFrames[$frameKey] = 0 }
                    $sourceFrames[$frameKey]++
                }
            }
        }
        if ($sourceIds.Count -eq 0) {
            Add-Uncovered 'G7' 'UNCOVERED(creation-metrics-missing)' @{ reason = 'ON A projectile-case-events.tsv missing or has no source_created rows'; path = $onEventsPath }
        } else {
            $sourcePeak = 0
            foreach ($frameKey in $sourceFrames.Keys) { if ($sourceFrames[$frameKey] -gt $sourcePeak) { $sourcePeak = $sourceFrames[$frameKey] } }
            Add-Check 'G7' 'p6-created-total' ($sourceIds.Count -eq $expectedTotal) @{ createdDistinct = $sourceIds.Count; expectedTotal = $expectedTotal; peakPerFrame = $sourcePeak; source = 'A source_created' }
        }
        $bEventsPath = Join-Path $on.root 'B/projectile-case-events.tsv'
        $onBirthEvents = Read-Delimited $bEventsPath ([char]9)
        $replicaIds = New-Object System.Collections.Generic.HashSet[uint32]
        $replicaFrames = @{}
        $snapshotFrames = @{}
        if ($null -ne $onBirthEvents) {
            foreach ($row in $onBirthEvents.Rows) {
                $stageValue = [string](Get-PropertyValue $row 'stage')
                $idValue = ConvertTo-Number (Get-PropertyValue $row 'id')
                $frameValue = ConvertTo-Number (Get-PropertyValue $row 'frame')
                if ($null -eq $idValue -or $null -eq $frameValue) { continue }
                if ($stageValue -eq 'replica_created') {
                    $null = $replicaIds.Add([uint32]$idValue)
                    $frameKey = [string][int]$frameValue
                    if (-not $replicaFrames.ContainsKey($frameKey)) { $replicaFrames[$frameKey] = 0 }
                    $replicaFrames[$frameKey]++
                } elseif ($stageValue -eq 'snapshot_received') {
                    if (-not $snapshotFrames.ContainsKey([uint32]$idValue)) { $snapshotFrames[[uint32]$idValue] = [int]$frameValue }
                }
            }
        }
        $closeCountersAvailable = ($null -ne $counters -and $counters.Count -gt 0)
        if ($replicaIds.Count -eq 0) {
            if (-not $closeCountersAvailable -and $sourceIds.Count -eq 0) {
                Add-Uncovered 'G7' 'UNCOVERED(creation-metrics-missing)' @{ reason = 'ON B has no replica_created rows and neither A source_created nor close counters are available'; arm = 'on'; bEvents = $bEventsPath }
            } else {
                # momus N1：ON staged 路径（CreateRemoteProjectileCore）本就不发 replica_created；
                # 只要 A source_created 或 close counters 可用，就不能拿 ON 的 0 行判失败。
                Add-Evidence 'G7' 'on-replica-created-absent' @{ reason = 'ON B has no replica_created rows: the staged path creates via CreateRemoteProjectileCore (patch binds CreateRemoteProjectile)'; sourceCreated = $sourceIds.Count; closeCountersAvailable = $closeCountersAvailable; bEvents = $bEventsPath; note = 'ON per-frame replica_created peak is not applicable; ON creation denominator uses A source_created + close counters' }
            }
        } else {
            $replicaPeak = 0
            foreach ($frameKey in $replicaFrames.Keys) { if ($replicaFrames[$frameKey] -gt $replicaPeak) { $replicaPeak = $replicaFrames[$frameKey] } }
            Add-Check 'G7' 'p6-replica-created-peak' ($replicaPeak -le $script:Thresholds.commitWindowPerFrame) @{ peak = $replicaPeak; limit = $script:Thresholds.commitWindowPerFrame; ids = $replicaIds.Count; note = 'per-frame replica_created count on B (same-process create); commit window bound' }
            $latencies = New-Object System.Collections.Generic.List[double]
            foreach ($idValue in $replicaIds) {
                if (-not $snapshotFrames.ContainsKey($idValue)) { continue }
                $created = $null
                foreach ($row in $onBirthEvents.Rows) {
                    if ([string](Get-PropertyValue $row 'stage') -ne 'replica_created') { continue }
                    if ([uint32](ConvertTo-Number (Get-PropertyValue $row 'id')) -ne $idValue) { continue }
                    $created = ConvertTo-Number (Get-PropertyValue $row 'frame'); break
                }
                if ($null -eq $created) { continue }
                $latencies.Add([double]([int]$created - $snapshotFrames[$idValue]))
            }
            if ($latencies.Count -gt 0) {
                $latencyArray = $latencies.ToArray()
                Add-Evidence 'G7' 'p6-first-visible-latency' @{ samples = $latencyArray.Length; p50 = (Get-Percentile $latencyArray 0.5); p95 = (Get-Percentile $latencyArray 0.95); max = (Get-Percentile $latencyArray 1.0); note = 'B same-process snapshot_received->replica_created frames; not a cross-process latency' }
            }
        }
        # 两臂分母差异（ON staged=0 replica_created，OFF fallback=逐成员行）：只作证据，不用 ON 的 0 判失败。
        $offReplicaCount = 0
        if ($null -ne $off) {
            $offEvents = Read-Delimited (Join-Path $off.root 'B/projectile-case-events.tsv') ([char]9)
            if ($null -ne $offEvents) {
                $offReplicaIds = New-Object System.Collections.Generic.HashSet[uint32]
                foreach ($row in $offEvents.Rows) {
                    if ([string](Get-PropertyValue $row 'stage') -ne 'replica_created') { continue }
                    $idValue = ConvertTo-Number (Get-PropertyValue $row 'id')
                    if ($null -ne $idValue) { $null = $offReplicaIds.Add([uint32]$idValue) }
                }
                $offReplicaCount = $offReplicaIds.Count
            }
        }
        Add-Evidence 'G7' 'creation-denominators' @{ onReplicaCreated = $replicaIds.Count; offReplicaCreated = $offReplicaCount; onSourceCreated = $sourceIds.Count; note = 'ON staged path emits 0 replica_created; OFF fallback path emits per-member replica_created; denominators differ by design, ON 0 is not a failure' }
        # momus N3：G7 只收 Performance/Off 两个 run，没有 M1 trace 输入；P6 的 prepare/commit 延迟
        # 由 M1 trace / G4 收据另算，不在 G7 伪算，也不为此扩 G7 入参。
        Add-Evidence 'G7' 'p6-latency-boundary' @{ note = 'P6 prepare/commit latency is measured by the M1 trace arm / G4 receipts, not by G7; G7 only reports B snapshot_received->replica_created when the arm actually emits replica_created rows' }
    }
}

function Get-VanishBeforeCommitIds($A, $B) {
    # 第三类：client receive+prepare、host native_destruction、client remove_received、但从未 commit。
    $eventsA = Convert-EventTable $A.Events
    $eventsB = Convert-EventTable $B.Events
    $commitIds = New-Object System.Collections.Generic.HashSet[uint32]
    $prepareIds = New-Object System.Collections.Generic.HashSet[uint32]
    $receiveIds = New-Object System.Collections.Generic.HashSet[uint32]
    foreach ($row in $B.BirthParsed.Rows) {
        $id32 = [uint32]$row.Id
        if ($row.Stage -eq 'commit') { $null = $commitIds.Add($id32) }
        elseif ($row.Stage -eq 'prepare') { $null = $prepareIds.Add($id32) }
        elseif ($row.Stage -eq 'receive') { $null = $receiveIds.Add($id32) }
    }
    $removed = New-Object System.Collections.Generic.HashSet[uint32]
    $destroyed = New-Object System.Collections.Generic.HashSet[uint32]
    if ($null -ne $eventsB) { foreach ($k in $eventsB.Keys) { foreach ($e in $eventsB[$k]) { if ($e.Stage -eq 'remove_received' -or $e.Stage -eq 'replica_expired') { $null = $removed.Add([uint32]$k); break } } } }
    if ($null -ne $eventsA) { foreach ($k in $eventsA.Keys) { foreach ($e in $eventsA[$k]) { if ($e.Stage -eq 'native_destruction') { $null = $destroyed.Add([uint32]$k); break } } } }
    $list = New-Object System.Collections.Generic.List[uint32]
    foreach ($idValue in $receiveIds) {
        if ($commitIds.Contains($idValue)) { continue }
        if (-not $prepareIds.Contains($idValue)) { continue }
        if (-not $removed.Contains($idValue)) { continue }
        if (-not $destroyed.Contains($idValue)) { continue }
        $list.Add($idValue)
    }
    return $list
}

function Invoke-FirstVisible {
    param($A, $B)
    # #248-b1 addendum A3 / momus REVISE ⑥：FIRST_VISIBLE_CROSS_END 是独立新轴，不并入 G0。
    # 判据钉死：①同端组内首见一致：普通组 spread=0（B 端 first-visible ≡ commit 帧，与 G0
    # same-frame-commit 同口径）；注入组按 sisyphus 追认允许 ≤1（原组/catch-up 分帧属设计行为）；
    # ②跨端只比 groupKey/成员身份/计数；跨进程帧号不可相减（plan §4/§5）⇒ 不写"跨端 ≤1 帧"。
    # 不可得或不可对齐 ⇒ UNCOVERED(first-visible)（不是 PASS，也不是 FAIL）。
    if ($null -eq $A.BirthParsed -or $null -eq $B.BirthParsed) {
        Add-Uncovered 'FIRST_VISIBLE_CROSS_END' 'UNCOVERED(first-visible)' @{ reason = 'birth-group.csv missing on one end; host/client first-visible not comparable' }
        return
    }
    $commitRowsById = @{}
    foreach ($row in $B.BirthParsed.Rows) {
        if ($row.Stage -ne 'commit') { continue }
        $id32 = [uint32]$row.Id
        if (-not $commitRowsById.ContainsKey($id32)) { $commitRowsById[$id32] = New-Object System.Collections.Generic.List[int] }
        $commitRowsById[$id32].Add([int]$row.Frame)
    }
    $sendByKey = @{}
    foreach ($row in $A.BirthParsed.Rows) {
        if ($row.Stage -ne 'send') { continue }
        $key32 = [uint32]$row.GroupKey
        if (-not $sendByKey.ContainsKey($key32)) { $sendByKey[$key32] = New-Object System.Collections.Generic.HashSet[uint32] }
        $null = $sendByKey[$key32].Add([uint32]$row.Id)
    }
    $groupsJudged = 0
    $groupsUnavailable = 0
    $sameEndViolations = 0
    $identityViolations = 0
    $details = New-Object System.Collections.Generic.List[object]
    foreach ($group in $script:CaseGroups) {
        $memberCommitFrames = New-Object System.Collections.Generic.List[int]
        $missingCommit = 0
        foreach ($member in $group.Members) {
            $id32 = [uint32]$member
            if (-not $commitRowsById.ContainsKey($id32)) { $missingCommit++; continue }
            foreach ($frameValue in $commitRowsById[$id32]) { $memberCommitFrames.Add([int]$frameValue) }
        }
        if ($memberCommitFrames.Count -eq 0) {
            $groupsUnavailable++
            $details.Add([pscustomobject]@{ groupKey = $group.Key; status = 'UNCOVERED(no-client-commit)'; members = $group.Members.Count; missingCommit = $missingCommit })
            continue
        }
        $groupsJudged++
        $spread = ($memberCommitFrames | Measure-Object -Maximum).Maximum - ($memberCommitFrames | Measure-Object -Minimum).Minimum
        # 跨端身份（同 groupKey）：B 端有 commit 的 id 必须属于 A 端该组 send 集合；计数只作证据。
        $identityOk = $true
        $foreignIds = New-Object System.Collections.Generic.List[uint32]
        if ($sendByKey.ContainsKey([uint32]$group.Key)) {
            $sendSet = $sendByKey[[uint32]$group.Key]
            foreach ($id32 in $commitRowsById.Keys) {
                if (-not $group.Members.Contains($id32)) { continue }
                if (-not $sendSet.Contains($id32)) { $identityOk = $false; $foreignIds.Add([uint32]$id32) }
            }
        } else {
            $identityOk = $false
        }
        # sisyphus 2026-10-23 追认分层定义：普通组内 first-visible 同帧 = spread 0（与 G0
        # same-frame-commit 同口径）；只有注入组（原组/catch-up 分帧属于设计行为）允许 ≤1 帧，
        # 并在 detail 标 injection=true；不允许用 ≤1 放宽普通组。
        $injectedGroup = ($null -ne $script:InjectedPartialKeys -and $script:InjectedPartialKeys -contains $group.Key)
        $spreadLimit = if ($injectedGroup) { 1 } else { 0 }
        $sameEndOk = ($spread -le $spreadLimit)
        if (-not $sameEndOk) { $sameEndViolations++ }
        if (-not $identityOk) { $identityViolations++ }
        $details.Add([pscustomobject]@{
            groupKey = $group.Key; status = $(if ($sameEndOk -and $identityOk) { 'judged' } else { 'UNCOVERED(first-visible)' })
            clientCommitFrames = @($memberCommitFrames | Sort-Object -Unique); clientSpread = $spread
            members = $group.Members.Count; clientCommittedMembers = ($group.Members.Count - $missingCommit); missingCommit = $missingCommit
            hostSendMembers = $(if ($sendByKey.ContainsKey([uint32]$group.Key)) { $sendByKey[[uint32]$group.Key].Count } else { 0 })
            identityOk = $identityOk; foreignIds = @($foreignIds | Sort-Object)
            injected = $injectedGroup; spreadLimitFrames = $spreadLimit
            note = 'host capture/send frames are per-process and deliberately not subtracted from client commit frames'
        })
    }
    Add-DetailRow 'FIRST_VISIBLE_CROSS_END' 'group-first-visible' $details
    if ($groupsJudged -eq 0) {
        Add-Uncovered 'FIRST_VISIBLE_CROSS_END' 'UNCOVERED(first-visible)' @{ reason = 'no case group had a client commit row; first-visible frame unavailable'; groups = $script:CaseGroups.Count; groupsUnavailable = $groupsUnavailable }
        return
    }
    # momus N2：不可得的组不得静默——只要有组拿不到 client commit 行就记全局 UNCOVERED(first-visible)。
    if ($groupsUnavailable -gt 0) {
        Add-Uncovered 'FIRST_VISIBLE_CROSS_END' 'UNCOVERED(first-visible)' @{ reason = 'case groups without any client commit row; first-visible not observable for them'; groupsUnavailable = $groupsUnavailable; groupsJudged = $groupsJudged; unavailableGroups = @($details | Where-Object { $_.status -eq 'UNCOVERED(no-client-commit)' } | ForEach-Object { $_.groupKey }) }
    }
    Add-Check 'FIRST_VISIBLE_CROSS_END' 'same-end-first-visible' ($sameEndViolations -eq 0) @{ groups = $groupsJudged; violations = $sameEndViolations; spreadLimitFrames = 0; injectedSpreadLimitFrames = 1; definition = 'client first-visible == commit frame; ordinary groups must share one frame (spread 0, same as G0 same-frame-commit); injected groups split original/catch-up commit frames by design and are allowed spread <=1'; note = 'same-end only' }
    if ($sameEndViolations -gt 0) {
        Add-Uncovered 'FIRST_VISIBLE_CROSS_END' 'UNCOVERED(first-visible)' @{ reason = 'same-end first-visible inconsistency: group commit frames differ'; groups = $sameEndViolations; detail = @($details | Where-Object { $_.status -ne 'judged' }) }
    }
    Add-Check 'FIRST_VISIBLE_CROSS_END' 'cross-end-group-identity' ($identityViolations -eq 0) @{ groups = $groupsJudged; violations = $identityViolations; compared = 'groupKey + member identity + counts'; note = 'cross-process frame numbers are never subtracted' }
    if ($identityViolations -gt 0) {
        Add-Uncovered 'FIRST_VISIBLE_CROSS_END' 'UNCOVERED(first-visible)' @{ reason = 'cross-end identity mismatch for the same groupKey'; groups = $identityViolations; detail = @($details | Where-Object { -not $_.identityOk }) }
    }
}
function Invoke-Analysis {
    param([string]$HostRoot, [string]$ClientRoot, [string]$CaseName, [int]$CaseCount, [string]$OutDir)
    $script:Ctx = @{
        Case = $CaseName; Count = $CaseCount
        Checks = [ordered]@{ G0 = 0; G1 = 0; G2 = 0; G3 = 0; G4 = 0; G5 = 0; G6 = 0; G7 = 0; FIRST_VISIBLE_CROSS_END = 0 }
        Fails = [ordered]@{ G0 = @(); G1 = @(); G2 = @(); G3 = @(); G4 = @(); G5 = @(); G6 = @(); G7 = @(); FIRST_VISIBLE_CROSS_END = @() }
        Uncov = [ordered]@{ G0 = @(); G1 = @(); G2 = @(); G3 = @(); G4 = @(); G5 = @(); G6 = @(); G7 = @(); FIRST_VISIBLE_CROSS_END = @() }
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
    # #248c 轴3/轴4 输入（缺省从 run 目录解析；显式参数优先）
    $injectTable = $B.Inject
    if ($null -eq $injectTable) { $injectTable = $A.Inject }
    if (-not [string]::IsNullOrWhiteSpace($InjectionCsv)) { $injectTable = Read-Delimited $InjectionCsv }
    $sealTable = $B.Seal
    if ($null -eq $sealTable) { $sealTable = $A.Seal }
    if (-not [string]::IsNullOrWhiteSpace($SealCsv)) { $sealTable = Read-Delimited $SealCsv }
    $script:InjectRows = Convert-InjectTable $injectTable
    $script:InjectPlan = Get-InjectionPlan $script:InjectRows
    $script:SealRows = Convert-SealTable $sealTable
    $script:SealByKey = Get-SealByKey $script:SealRows
    $script:InjectTablePath = if (-not [string]::IsNullOrWhiteSpace($InjectionCsv)) { $InjectionCsv } else { Resolve-RunFile $ClientRoot 'birth-group-inject.csv' }
    $script:SealTablePath = if (-not [string]::IsNullOrWhiteSpace($SealCsv)) { $SealCsv } else { Resolve-RunFile $ClientRoot 'birth-group-seal.csv' }
    $script:VanishBeforeCommitIds = @(Get-VanishBeforeCommitIds $A $B)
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
        if ($null -ne $script:SealByKey -and $script:SealByKey.Count -gt 0) { Invoke-G0Seal $A $B }
        if ($null -ne $script:InjectPlan) { Invoke-G6 $A $B }
        Invoke-FirstVisible $A $B
    }
    $axisNames = @('G0', 'G1', 'G2', 'G3', 'G4', 'G5', 'FIRST_VISIBLE_CROSS_END')
    if ($null -ne $script:InjectPlan) { $axisNames += 'G6' }
    if (-not [string]::IsNullOrWhiteSpace($PerformanceRun) -or -not [string]::IsNullOrWhiteSpace($OffRun)) { $axisNames += 'G7'; Invoke-G7 -PerformanceRun $PerformanceRun -OffRun $OffRun }
    $axes = [ordered]@{}
    $axisStatus = [ordered]@{}
    foreach ($axis in $axisNames) {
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
        hostInject = Get-FileSha256 (Resolve-RunFile $HostRoot 'birth-group-inject.csv')
        hostSeal = Get-FileSha256 (Resolve-RunFile $HostRoot 'birth-group-seal.csv')
        hostClose = Get-FileSha256 (Resolve-RunFile $HostRoot 'birth-group-close.json')
        clientInject = Get-FileSha256 (Resolve-RunFile $ClientRoot 'birth-group-inject.csv')
        clientSeal = Get-FileSha256 (Resolve-RunFile $ClientRoot 'birth-group-seal.csv')
        clientClose = Get-FileSha256 (Resolve-RunFile $ClientRoot 'birth-group-close.json')
        injectionCsv = Get-FileSha256 $script:InjectTablePath
        sealCsv = Get-FileSha256 $script:SealTablePath
        performanceRun = $PerformanceRun
        offRun = $OffRun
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
    $result['boundary'] = 'Offline analysis of one run; not a product acceptance; #25 ring input reused as #248 evidence. G0-d eq2: a send-side missing member without a destroy-before-flush evidence is treated as FAIL (unexplained loss); receive < send without injection is UNCOVERED(receive-gap) because tombstone skips are not derivable from the artifacts.'
    $result['boundaryNotes'] = @{
        sealEq2 = 'hostSendDistinct == hostCaptureDistinct - vanishBeforeFlush; vanish requires native_destruction at or before flushFrame+2, otherwise FAIL'
        rejectOld = 'product rejected a replayed/late packet when no receive row appears after the release frame (C7)'
        reorderBeyond = 'UNCOVERED(reorder-beyond-late-create-path) stays an explicit coverage limit'
        faultCsv = 'fault CSV keeps its frozen header; the trailing note text sits in the error column (semantic mismatch recorded, analyzer does not read error/note)'
        faultSelfCheck = 'fault self-check is formula-only (IsCandidate cases); native evidence relies on the inject CSV mapping, not on the self-check as a state-machine test'
    }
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
        sealTest = ($Scenario -eq 'seal-green' -or $Scenario -eq 'seal-red' -or $Scenario -eq 'seal-receive-gap')
        axis3 = ($Scenario -eq 'inject-partial')
        axis3GeometryExcluded = ($Scenario -eq 'inject-geometry-excluded')
        coverageGap = ($Scenario -eq 'g2-coverage-gap')
        vanishLong = ($Scenario -eq 'vanish-sensitive')
        perfArm = ($Scenario -like 'perf-*')
        receiveOps = ($Scenario -eq 'seal-green' -or $Scenario -eq 'seal-red' -or $Scenario -eq 'seal-receive-gap' -or $Scenario -eq 'inject-partial' -or $Scenario -eq 'inject-geometry-excluded')
        receiveGap = ($Scenario -eq 'seal-receive-gap')
    }
    if ($mods.vanishLong) { $vanishOffset = 20 }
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
            $captureGroup = if ($mods.receiveOps) { $g } else { 0 }
            $capture = "$captureFrame,capture,$captureGroup,$id,$ordinal,$count,0,1.0,$x,$y,1000,5.0,$($captureFrame + 1),0,$hostX,$hostY,0,1,1,0"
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
            if ($mods.receiveOps -and -not ($mods.receiveGap -and $g -eq 2 -and $ordinal -eq 0)) {
                $bBirth.Add("$($commitFrame - 1 + $bShift),receive,$g,$id,$ordinal,$count,0,1.2,$x,$y,1000,5.0,$($commitFrame - 1 + $bShift),1,,,,,,0")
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
            # g2-coverage-gap：id 1 完全没有 client stall 行 ⇒ G2 必须显式记 coverage-missing（不得静默）。
            if (-not $mods.noStall -and -not ($mods.coverageGap -and $id -eq 1)) {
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
    if ($mods.vanishLong) { $caseJson['vanishSensitive'] = $true }
    $caseText = $caseJson | ConvertTo-Json
    Write-Text (Join-Path $Root 'A/projectile-case.json') @($caseText)
    Write-Text (Join-Path $Root 'B/projectile-case.json') @($caseText)
    if ($mods.sealTest) {
        $sealLines = New-Object System.Collections.Generic.List[string]
        $sealLines.Add('frame,seconds,role,groupKey,sealTotal,sealLength,decoded,accepted,sourceMillisHeader')
        foreach ($g in 1..$groups) {
            $sealTotal = $count
            if ($Scenario -eq 'seal-red' -and $g -eq 1) { $sealTotal = $count + 1 }
            $sealFrame = $commitFrames[$g - 1] - 1
            $sealLines.Add("$sealFrame,$([Math]::Round($sealFrame / 60.0, 6)),B,$g,$sealTotal,16,1,1,$g")
        }
        Write-Text (Join-Path $Root 'B/birth-group-seal.csv') $sealLines.ToArray()
    }
    if ($mods.axis3 -or $mods.axis3GeometryExcluded) {
        $injectLines = New-Object System.Collections.Generic.List[string]
        $injectLines.Add('role,mode,frame,seconds,action,groupKey,variant,packetSeq,recordCount,delayMs,dueSeconds,sealSeen,releaseFrame,releaseSeconds,delivered,applied,error,ids')
        if ($mods.axis3GeometryExcluded) {
            # observe-only drop-member：G0/G1 必须显式排除该组几何并记 UNCOVERED，不得静默跳过。
            $injectLines.Add((@('B', 'waves', '100', '1.666667', 'observe', '1', 'drop-member', '1', "$count", '', '', '0', '', '', '0', '', '', '') -join ','))
        } else {
        $ids1 = (@(1..$count) | ForEach-Object { $_ }) -join ' '
        $ids2 = (@(1..$count) | ForEach-Object { $_ + $count }) -join ' '
        $injectRows = @(
            @{ a = 'observe'; g = 1; v = 'clean'; s = 1; f = 100; sec = '1.0'; rf = ''; rs = ''; d = ''; ap = ''; ids = '' },
            @{ a = 'hold'; g = 1; v = 'clean'; s = 2; f = 100; sec = '1.0'; rf = ''; rs = ''; d = '0'; ap = '0'; ids = $ids1 },
            @{ a = 'confirm-clean'; g = 1; v = 'clean'; s = 3; f = 101; sec = '1.1'; rf = ''; rs = ''; d = ''; ap = '1'; ids = '' },
            @{ a = 'release-clean'; g = 1; v = 'clean'; s = 2; f = 101; sec = '1.1'; rf = '101'; rs = '1.1'; d = '1'; ap = '0'; ids = $ids1 },
            @{ a = 'observe'; g = 2; v = 'dup-member'; s = 1; f = 110; sec = '1.2'; rf = ''; rs = ''; d = ''; ap = ''; ids = '' },
            @{ a = 'hold'; g = 2; v = 'dup-member'; s = 2; f = 110; sec = '1.2'; rf = ''; rs = ''; d = '0'; ap = '0'; ids = $ids2 },
            @{ a = 'confirm-dup'; g = 2; v = 'dup-member'; s = 3; f = 111; sec = '1.3'; rf = ''; rs = ''; d = '1'; ap = '1'; ids = $ids2 },
            @{ a = 'release-dup'; g = 2; v = 'dup-member'; s = 2; f = 111; sec = '1.3'; rf = '111'; rs = '1.3'; d = '1'; ap = '0'; ids = $ids2 },
            @{ a = 'release-dup-replay'; g = 2; v = 'dup-member'; s = 2; f = 111; sec = '1.3'; rf = '111'; rs = '1.3'; d = '1'; ap = '0'; ids = $ids2 }
        )
        foreach ($r in $injectRows) {
            $injectLines.Add((@('B', 'waves', "$($r.f)", $r.sec, $r.a, "$($r.g)", $r.v, "$($r.s)", "$count", '', '', '0', $r.rf, $r.rs, $r.d, $r.ap, '', $r.ids) -join ','))
        }
        }
        Write-Text (Join-Path $Root 'B/birth-group-inject.csv') $injectLines.ToArray()
    }
    if ($mods.perfArm) {
        # #248-b1 轴4 合成：perf-on/perf-off 双臂。帧分位主源是 projectile-case-frames.tsv（tab 分隔，
        # 每行 frameMs），frame-times.tsv 只写 header（收据门用）。no-off = 没有 OFF 臂；
        # no-frames = OFF 臂只有 header；improved/regress 决定 ON/OFF 的 frameMs 水平。
        $perfVariant = $Scenario
        # 合成 perf 臂必须与主合成 run 同形（同 waveCount/成员数），否则 G7 账本期望对不上；
        # 真实窗两臂同夹具，$count/$groups 与 M1 一致。
        $perfMembers = $count * $groups
        $tab = [char]9
        $onRoot = Join-Path $Root 'perf-on'
        $offRoot = Join-Path $Root 'perf-off'
        $frameHeader = (@('seconds', 'phase', 'frameMs', 'worldProjectiles', 'gc0', 'frame', 'startTick', 'endTick', 'startPhase', 'endPhase', 'startGc0') -join $tab)
        $frameTimesHeader = 'seconds,frame,frameMs,gc0,startGc0'
        $onBaseMs = if ($perfVariant -eq 'perf-off-regress') { 30.0 } else { 12.5 }
        $offBaseMs = if ($perfVariant -eq 'perf-off-regress') { 10.0 } else { 20.0 }
        $writeArms = @(@{ root = $onRoot; baseMs = $onBaseMs; empty = $false })
        if ($perfVariant -ne 'perf-no-off') { $writeArms += @{ root = $offRoot; baseMs = $offBaseMs; empty = ($perfVariant -eq 'perf-off-no-frames') } }
        foreach ($armSpec in $writeArms) {
            foreach ($peer in @('A', 'B')) {
                $peerRoot = Join-Path $armSpec.root $peer
                $null = New-Item -ItemType Directory -Path $peerRoot -Force
                $frameLines = New-Object System.Collections.Generic.List[string]
                $frameLines.Add($frameHeader)
                if (-not $armSpec.empty) {
                    for ($i = 0; $i -lt 40; $i++) {
                        $ms = $armSpec.baseMs + ($i % 4)
                        $frameLines.Add((@([Math]::Round($i / 60.0, 6), 1, $ms, 0, 0, $i, 0, 0, 1, 1, 0) -join $tab))
                    }
                }
                Write-Text (Join-Path $peerRoot 'projectile-case-frames.tsv') $frameLines.ToArray()
                Write-Text (Join-Path $peerRoot 'frame-times.tsv') @($frameTimesHeader)
            }
        }
        $perfCase = ('{"schema":1,"case":"enemy-ring","waveCount":' + $groups + ',"sourceCreated":' + $perfMembers + ',"requestedTotal":' + $perfMembers + ',"count":' + $count + '}')
        Write-Text (Join-Path $onRoot 'A/projectile-case.json') @($perfCase)
        if ($perfVariant -ne 'perf-no-off') {
            # ON 臂创建/队列指标源：A source_created（staged 路径）+ B close counters + B replica_created（此合成）。
            $aEventLines = New-Object System.Collections.Generic.List[string]
            $aEventLines.Add((@('id', 'stage', 'frame', 'seconds', 'wave', 'ordinal') -join $tab))
            $bEventLines = New-Object System.Collections.Generic.List[string]
            $bEventLines.Add((@('id', 'stage', 'frame', 'seconds', 'wave', 'ordinal') -join $tab))
            for ($i = 0; $i -lt $perfMembers; $i++) {
                $eventId = $i + 1
                $wave = [int]([Math]::Floor($i / $count))
                $ordinal = $i % 8
                $sourceFrame = 100 + [int]([Math]::Floor($i / 5))
                $replicaFrame = 110 + [int]([Math]::Floor($i / 5))
                $aEventLines.Add((@($eventId, 'source_created', $sourceFrame, '1.0', $wave, $ordinal) -join $tab))
                $bEventLines.Add((@($eventId, 'snapshot_received', ($replicaFrame - 5), '1.0', $wave, $ordinal) -join $tab))
                $bEventLines.Add((@($eventId, 'replica_created', $replicaFrame, '1.1', $wave, $ordinal) -join $tab))
            }
            Write-Text (Join-Path $onRoot 'A/projectile-case-events.tsv') $aEventLines.ToArray()
            Write-Text (Join-Path $onRoot 'B/projectile-case-events.tsv') $bEventLines.ToArray()
            $closeText = ('{"schema":1,"role":"B","counters":"off=0;committedMembers=' + $perfMembers + ';missing=0;unsealed=0;overflowGroups=0;overflowMembers=0;splitMembers=0;splitFrames=0;prepared=0;held=0;templateDeferred=0"}')
            Write-Text (Join-Path $onRoot 'B/birth-group-close.json') @($closeText)
        }
    }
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
        @{ name = 'frame-offset'; expect = 'PASS'; exit = 0; case = 'enemy-ring' },
        # #248c 新场景：seal 三式（绿/红/收据缺口）、注入变体边界、轴4 无 OFF 臂
        @{ name = 'seal-green'; expect = 'PASS'; exit = 0; case = 'enemy-ring' },
        @{ name = 'seal-red'; expect = 'FAIL'; exit = 1; case = 'enemy-ring' },
        @{ name = 'seal-receive-gap'; expect = 'PARTIAL'; exit = 2; case = 'enemy-ring' },
        @{ name = 'inject-partial'; expect = 'PARTIAL'; exit = 2; case = 'enemy-ring' },
        # #248-b1 新增：G2 覆盖缺口、G1 注入排除、G4 敏感性、P5/P6 三臂（improved/regress/no-frames）。
        @{ name = 'g2-coverage-gap'; expect = 'PARTIAL'; exit = 2; case = 'enemy-ring'; mustUncovered = @('G2:UNCOVERED(coverage-missing)') },
        @{ name = 'inject-geometry-excluded'; expect = 'PARTIAL'; exit = 2; case = 'enemy-ring'; mustUncovered = @('G1:UNCOVERED(injected-groups-excluded)') },
        @{ name = 'vanish-sensitive'; expect = 'PARTIAL'; exit = 2; case = 'enemy-ring'; mustUncovered = @('G4:UNCOVERED(vanish-window)') },
        @{ name = 'perf-no-off'; expect = 'PARTIAL'; exit = 2; case = 'enemy-ring'; perf = 'no-off'; mustUncovered = @('G7:UNCOVERED(no-off-arm)') },
        @{ name = 'perf-off-improved'; expect = 'PASS'; exit = 0; case = 'enemy-ring'; perf = 'improved' },
        @{ name = 'perf-off-regress'; expect = 'PARTIAL'; exit = 2; case = 'enemy-ring'; perf = 'regress'; mustUncovered = @('G7:UNCOVERED(threshold-exceeded)') },
        @{ name = 'perf-off-no-frames'; expect = 'PARTIAL'; exit = 2; case = 'enemy-ring'; perf = 'no-frames'; mustUncovered = @('G7:UNCOVERED(no-frame-timing)') }
    )
    $records = New-Object System.Collections.Generic.List[object]
    $failures = New-Object System.Collections.Generic.List[object]
    foreach ($scenario in $scenarios) {
      try {
        $root = Join-Path $OutDir ('inputs/' + $scenario.name)
        $null = New-Item -ItemType Directory -Path $root -Force
        New-SyntheticScenario $root $scenario.name
        $childOut = Join-Path $OutDir ('out-' + $scenario.name)
        $childArgs = @('-NoProfile', '-File', $PSCommandPath, '-Case', $scenario.case, '-Count', '8',
            '-HostRun', (Join-Path $root 'A'), '-ClientRun', (Join-Path $root 'B'), '-Out', $childOut)
        if ($scenario.perf) {
            $childArgs += @('-PerformanceRun', (Join-Path $root 'perf-on'))
            if ($scenario.perf -ne 'no-off') { $childArgs += @('-OffRun', (Join-Path $root 'perf-off')) }
        }
        $null = & $PW @childArgs
        $exitCode = $LASTEXITCODE
        $status = $null
        $partial = $null
        $childResult = $null
        $resultPath = Join-Path $childOut 'analyzer-result.json'
        if (Test-Path -LiteralPath $resultPath) {
            $childResult = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
            $status = $childResult.status
            $partial = $childResult.partial
        }
        # mustUncovered：证明新 UNCOVERED 分支有牙；合成输入改坏时对应场景必须转红。
        $mustUncovered = @()
        if ($null -ne $scenario.mustUncovered) { $mustUncovered = @($scenario.mustUncovered) }
        $missingUncovered = @()
        foreach ($code in $mustUncovered) {
            if ($null -eq $childResult -or -not (@($childResult.uncovered) -contains $code)) { $missingUncovered += $code }
        }
        $ok = ($exitCode -eq $scenario.exit) -and ($status -eq $scenario.expect) -and ($null -ne $partial) -and ($missingUncovered.Count -eq 0)
        if ($scenario.expect -eq 'PARTIAL') { $ok = $ok -and ($partial -eq $true) }
        $records.Add([pscustomobject]@{ name = $scenario.name; expect = $scenario.expect; status = $status; exit = $exitCode; partial = $partial; mustUncovered = $mustUncovered; missingUncovered = $missingUncovered; ok = $ok })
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
