param([Parameter(Mandatory = $true)][string]$Run, [string]$Out)
# #239 plan v5 §2 AC1/AC3 judge: reads only the two peers' probe outputs (no product calls, no Unity).
# Per-coin AC1 population: every coin the client actually saw within 12 units while standing still.
# A coin is covered only if it came within 1.5 units AND either was already inside 1.0 units or moved
# at least 0.5 units with at least half of that displacement pointing at the client.  Excluded coins are
# listed with a reason instead of being silently dropped, and an empty population fails (never passes).
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$tab = [string][char]9
$Ac1MinProjection = 0.5
$Ac1ApproachDistance = 1.5
$Ac1AlreadyDistance = 1.0
$Ac1MinDisplacement = 0.5
$Ac1MaxPairSeconds = 0.5
$Ac1MaxPlayerDrift = 0.1
$Ac1WindowPhase = 'window'
$SweepExpectedTotal = 10
$requiredSample = @('phase','t','role','coinId','sharedX','sharedY','replicaX','replicaY','playerX','playerY','dRep','dShared','mover','pm','preventPickup','claimState')
$requiredResult = @('role','slot','walletBefore','walletAfter','walletDelta','rejectsBefore','rejectsAfter','rejectDelta',
    'starvedBefore','starvedAfter','starvedDelta','survivors','preventResidual','claims','incomeCommitted','pieces','pieceSum')
$piecesA = 0
$failures = [Collections.Generic.List[string]]::new()
$checks = [Collections.Generic.List[object]]::new()
function Add-Check([string]$name, [bool]$ok, [string]$detail) {
    $checks.Add([ordered]@{ check = $name; ok = $ok; detail = $detail })
    if (-not $ok) { $failures.Add($name + ': ' + $detail) }
    Write-Output (("PICKUP-SWEEP-ANALYSIS {0} {1} {2}" -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $name, $detail))
}
function Read-Tsv([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    $lines = @([IO.File]::ReadAllLines($path) | Where-Object { $_.Trim().Length -gt 0 })
    if ($lines.Count -eq 0) { return $null }
    $head = $lines[0].Split($tab)
    $rows = [Collections.Generic.List[object]]::new()
    for ($i = 1; $i -lt $lines.Count; $i++) {
        $cells = $lines[$i].Split($tab)
        $row = @{}
        for ($c = 0; $c -lt $head.Count; $c++) { $row[$head[$c]] = if ($c -lt $cells.Count) { $cells[$c] } else { '' } }
        $rows.Add($row)
    }
    return [pscustomobject]@{ Header = $head; Rows = $rows }
}
function Get-Cell($row, [string]$name) { if ($row.ContainsKey($name)) { return $row[$name] } return '' }
function To-Double([string]$text) { $v = 0.0; if ([double]::TryParse($text, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$v)) { return $v } return $null }

$roleDirs = @{}
foreach ($role in @('A','B')) {
    $dir = Join-Path $Run $role
    $roleDirs[$role] = $dir
    if (-not (Test-Path -LiteralPath $dir)) { Add-Check ('schema-' + $role) $false ('missing role directory ' + $dir) }
}
$samples = @{}
$results = @{}
foreach ($role in @('A','B')) {
    if (-not (Test-Path -LiteralPath $roleDirs[$role])) { continue }
    $samplePath = Join-Path $roleDirs[$role] ('pickup-sweep-samples-' + $role + '.tsv')
    $resultPath = Join-Path $roleDirs[$role] ('pickup-sweep-result-' + $role + '.tsv')
    # F5-1: the fixture writes into the role directory.  The shared pickup-sweep/ fallback keeps an older
    # layout readable instead of silently reporting missing files.
    if (-not (Test-Path -LiteralPath $resultPath)) {
        $fallbackResult = Join-Path (Join-Path $Run 'pickup-sweep') ('result-' + $role + '.tsv')
        if (Test-Path -LiteralPath $fallbackResult) { $resultPath = $fallbackResult }
    }
    $sampleSet = Read-Tsv $samplePath
    $resultSet = Read-Tsv $resultPath
    $samples[$role] = $sampleSet
    $results[$role] = $resultSet
    if ($null -eq $sampleSet) { Add-Check ('schema-samples-' + $role) $false ('missing sample file ' + $samplePath); continue }
    $missingSample = @($requiredSample | Where-Object { $sampleSet.Header -notcontains $_ })
    if ($missingSample.Count -gt 0) {
        Add-Check ('schema-samples-' + $role) $false ('sample columns missing: ' + ($missingSample -join ','))
        $samples[$role] = $null
    } else {
        Add-Check ('schema-samples-' + $role) $true ('rows=' + $sampleSet.Rows.Count)
    }
    if ($null -eq $resultSet) { Add-Check ('schema-result-' + $role) $false ('missing result file ' + $resultPath); continue }
    $missingResult = @($requiredResult | Where-Object { $resultSet.Header -notcontains $_ })
    if ($missingResult.Count -gt 0) {
        Add-Check ('schema-result-' + $role) $false ('result columns missing: ' + ($missingResult -join ','))
        $results[$role] = $null
    } else {
        Add-Check ('schema-result-' + $role) $true ('rows=' + $resultSet.Rows.Count)
    }
}

# ---- AC1: per-coin attraction toward the standing client ----
$coinReports = [Collections.Generic.List[object]]::new()
$eligible = 0
$covered = 0
$excluded = 0
if ($null -ne $samples['B']) {
    $windowRows = @($samples['B'].Rows | Where-Object { (Get-Cell $_ 'phase') -eq $Ac1WindowPhase })
    $byCoin = [ordered]@{}
    foreach ($row in $windowRows) {
        $id = [string](Get-Cell $row 'coinId')
        if (-not $byCoin.Contains($id)) { $byCoin[$id] = [Collections.Generic.List[object]]::new() }
        $byCoin[$id].Add($row)
    }
    foreach ($id in $byCoin.Keys) {
        $rows = @($byCoin[$id] | Sort-Object { [double](Get-Cell $_ 't') })
        $distances = @($rows | ForEach-Object { To-Double (Get-Cell $_ 'dRep') } | Where-Object { $null -ne $_ })
        $pmValues = @($rows | ForEach-Object { [string](Get-Cell $_ 'pm') })
        $moverValues = @($rows | ForEach-Object { [string](Get-Cell $_ 'mover') })
        if ($distances.Count -eq 0) { continue }
        $minDistance = ($distances | Measure-Object -Minimum).Minimum
        if (@($pmValues | Where-Object { $_ -eq '1' }).Count -eq 0) {
            $excluded++
            $coinReports.Add([ordered]@{ coinId = $id; status = 'excluded'; reason = 'moverAbsent'; minDRep = [Math]::Round($minDistance, 2); alreadyInReach = $false; projection = $null; moverActive = 0 })
            continue
        }
        $eligible++
        $lastDistance = $distances[$distances.Count - 1]
        # "already in reach" means the coin started inside 1.0 units AND stayed there; a coin that
        # started close and was dragged away is exactly the regression, so it must fail the direction test.
        $already = ($minDistance -le $Ac1AlreadyDistance) -and ($lastDistance -le $Ac1AlreadyDistance)
        $approach = $minDistance -le $Ac1ApproachDistance
        $bestProjection = $null
        $projected = $false
        for ($i = 0; $i -lt $rows.Count - 1; $i++) {
            $r0 = $rows[$i]; $r1 = $rows[$i + 1]
            $t0 = To-Double (Get-Cell $r0 't'); $t1 = To-Double (Get-Cell $r1 't')
            if ($null -eq $t0 -or $null -eq $t1) { continue }
            $dt = $t1 - $t0
            if ($dt -le 0 -or $dt -gt $Ac1MaxPairSeconds) { continue }
            $px = (To-Double (Get-Cell $r1 'playerX')) - (To-Double (Get-Cell $r0 'playerX'))
            $py = (To-Double (Get-Cell $r1 'playerY')) - (To-Double (Get-Cell $r0 'playerY'))
            if ([Math]::Sqrt($px * $px + $py * $py) -gt $Ac1MaxPlayerDrift) { continue }
            $dx = (To-Double (Get-Cell $r1 'replicaX')) - (To-Double (Get-Cell $r0 'replicaX'))
            $dy = (To-Double (Get-Cell $r1 'replicaY')) - (To-Double (Get-Cell $r0 'replicaY'))
            $displacement = [Math]::Sqrt($dx * $dx + $dy * $dy)
            if ($displacement -lt $Ac1MinDisplacement) { continue }
            # Direction is measured from the pair's first sample: the coin must have moved toward the
            # client that was standing there, not merely end up somewhere nearer the new player pose.
            $ux = (To-Double (Get-Cell $r0 'playerX')) - (To-Double (Get-Cell $r0 'replicaX'))
            $uy = (To-Double (Get-Cell $r0 'playerY')) - (To-Double (Get-Cell $r0 'replicaY'))
            $unit = [Math]::Sqrt($ux * $ux + $uy * $uy)
            if ($unit -lt 1e-6) { continue }
            $projection = ($dx * $ux + $dy * $uy) / $unit
            if ($null -eq $bestProjection -or $projection -gt $bestProjection) { $bestProjection = $projection }
            if ($projection -ge $Ac1MinProjection * $displacement) { $projected = $true; break }
        }
        $ok = $approach -and ($already -or $projected)
        if ($ok) { $covered++ }
        $reason = if ($ok) { '' } elseif (-not $approach) { 'neverReachedClient' } else { 'noDirectionalMotion' }
        $coinReports.Add([ordered]@{ coinId = $id; status = $(if ($ok) { 'covered' } else { 'failed' }); reason = $reason
            minDRep = [Math]::Round($minDistance, 2)
            alreadyInReach = $already
            projection = $(if ($null -eq $bestProjection) { $null } else { [Math]::Round($bestProjection, 2) })
            moverActive = @($moverValues | Where-Object { $_ -eq '1' }).Count })
    }
}
Add-Check 'ac1-population' (($eligible + $excluded) -gt 0) ('coins=' + ($eligible + $excluded) + ' eligible=' + $eligible + ' excluded=' + $excluded)
Add-Check 'ac1-eligible' ($eligible -gt 0) ('eligible coins with a live pickup mover=' + $eligible)
Add-Check 'ac1-direction' ($eligible -gt 0 -and $covered -eq $eligible) ('covered=' + $covered + '/' + $eligible)
if ($coinReports.Count -gt 0) {
    Write-Output ('PICKUP-SWEEP-ANALYSIS COINS ' + (($coinReports | ForEach-Object { $_.coinId + '=' + $_.status + $(if ($_.reason) { '(' + $_.reason + ')' } else { '' }) }) -join ' '))
}

# ---- AC2/AC3: per-role result facts ----
foreach ($role in @('A','B')) {
    if ($null -eq $results[$role] -or $results[$role].Rows.Count -eq 0) { Add-Check ('result-' + $role) $false 'no result row'; continue }
    $row = $results[$role].Rows[0]
    $walletBefore = To-Double (Get-Cell $row 'walletBefore'); $walletAfter = To-Double (Get-Cell $row 'walletAfter')
    $rejectsBefore = To-Double (Get-Cell $row 'rejectsBefore'); $rejectsAfter = To-Double (Get-Cell $row 'rejectsAfter')
    $starvedBefore = To-Double (Get-Cell $row 'starvedBefore'); $starvedAfter = To-Double (Get-Cell $row 'starvedAfter')
    $survivors = To-Double (Get-Cell $row 'survivors')
    $preventResidual = To-Double (Get-Cell $row 'preventResidual')
    $claims = To-Double (Get-Cell $row 'claims')
    $committed = To-Double (Get-Cell $row 'incomeCommitted')
    $pieces = To-Double (Get-Cell $row 'pieces')
    $pieceSum = To-Double (Get-Cell $row 'pieceSum')
    # F5-3: the row carries before/after AND delta; the delta column must agree with the two readings.
    $walletDeltaColumn = To-Double (Get-Cell $row 'walletDelta')
    $rejectDeltaColumn = To-Double (Get-Cell $row 'rejectDelta')
    $starvedDeltaColumn = To-Double (Get-Cell $row 'starvedDelta')
    Add-Check ('ac2-delta-columns-' + $role) ($walletDeltaColumn -eq ($walletAfter - $walletBefore) -and
        $rejectDeltaColumn -eq ($rejectsAfter - $rejectsBefore) -and
        $starvedDeltaColumn -eq ($starvedAfter - $starvedBefore)) ('walletDelta=' + $walletDeltaColumn + ' rejectDelta=' + $rejectDeltaColumn + ' starvedDelta=' + $starvedDeltaColumn)
    Add-Check ('ac2-wallet-' + $role) (($walletAfter - $walletBefore) -eq $SweepExpectedTotal) ('delta=' + ($walletAfter - $walletBefore) + ' expected=' + $SweepExpectedTotal)
    Add-Check ('ac2-pieces-' + $role) ($pieces -ge 1 -and $pieceSum -eq $SweepExpectedTotal) ('pieces=' + $pieces + ' sum=' + $pieceSum)
    Add-Check ('ac2-rejects-' + $role) ($rejectsAfter -eq $rejectsBefore) ('delta=' + ($rejectsAfter - $rejectsBefore))
    Add-Check ('ac2-starved-' + $role) ($starvedAfter -eq $starvedBefore) ('delta=' + ($starvedAfter - $starvedBefore))
    Add-Check ('ac3-survivors-' + $role) ($survivors -eq 0) ('survivors=' + $survivors)
    Add-Check ('ac3-prevent-' + $role) ($preventResidual -eq 0) ('preventResidual=' + $preventResidual)
    Add-Check ('ac3-claims-' + $role) ($claims -eq 0) ('openClaims=' + $claims)
    if ($role -eq 'A') {
        Add-Check 'ac2-income' ($committed -ge $SweepExpectedTotal) ('committed=' + $committed)
        # A-G3: the host process must never carry a client claim transaction for the sweep.
        Add-Check 'ag3-a-claims-zero' ($claims -eq 0) ('host openClaims=' + $claims)
        $script:piecesA = $pieces
    }
}
# parity of the live coin id sets (both processes must see the same world)
$aliveSets = @{}
foreach ($role in @('A','B')) {
    $file = Join-Path $roleDirs[$role] ('alive-' + $role + '.txt')
    if (-not (Test-Path -LiteralPath $file)) {
        $fallbackAlive = Join-Path (Join-Path $Run 'pickup-sweep') ('alive-' + $role + '.txt')
        if (Test-Path -LiteralPath $fallbackAlive) { $file = $fallbackAlive }
    }
    if (Test-Path -LiteralPath $file) {
        $raw = Get-Content -LiteralPath $file -Raw
        if ($null -eq $raw) { $raw = '' }
        $aliveSets[$role] = @($raw.Trim() -split ',' | Where-Object { $_.Length -gt 0 } | Sort-Object)
    }
}
if ($aliveSets.ContainsKey('A') -and $aliveSets.ContainsKey('B')) {
    $onlyA = @($aliveSets['A'] | Where-Object { $aliveSets['B'] -notcontains $_ })
    $onlyB = @($aliveSets['B'] | Where-Object { $aliveSets['A'] -notcontains $_ })
    Add-Check 'ac3-parity' ($onlyA.Count -eq 0 -and $onlyB.Count -eq 0) ('onlyA=' + ($onlyA -join ',') + ' onlyB=' + ($onlyB -join ','))
    Add-Check 'ac3-no-residue' ($aliveSets['A'].Count -eq 0 -and $aliveSets['B'].Count -eq 0) ('liveA=' + $aliveSets['A'].Count + ' liveB=' + $aliveSets['B'].Count)
    # A-G3: both processes must see the same live coin id set (the sweep leaves none).
    Add-Check 'ag3-live-sets' ($onlyA.Count -eq 0 -and $onlyB.Count -eq 0) ('setsEqual=' + (($onlyA.Count + $onlyB.Count) -eq 0) + ' onlyA=' + $onlyA.Count + ' onlyB=' + $onlyB.Count)
} else {
    Add-Check 'ac3-parity' $false 'alive-<role>.txt missing'
    Add-Check 'ac3-no-residue' $false 'alive-<role>.txt missing'
    Add-Check 'ag3-live-sets' $false 'alive-<role>.txt missing'
}
# ---- product readings from the host log (accepted/rejected/attract) ----
$hostLog = Join-Path $roleDirs['A'] 'player.log'
$readings = [ordered]@{}
if (Test-Path -LiteralPath $hostLog) {
    $logText = [IO.File]::ReadAllText($hostLog)
    $rejected = [regex]::Matches($logText, 'Coin claim rejected: coin=(\d+)')
    $accepted = [regex]::Matches($logText, 'Coin claim accepted: coin=(\d+).*?distance=([0-9.]+)')
    $attract = [regex]::Matches($logText, 'COIN-ATTRACT coin=(\d+) slot=(\d+) mode=(\w+)')
    $acceptedDistances = @()
    $badAcceptedLines = [Collections.Generic.List[string]]::new()
    foreach ($match in $accepted) {
        $acceptedDistance = [double]$match.Groups[2].Value
        $acceptedDistances += $acceptedDistance
        # A-G2: an accepted claim must report a real in-radius distance; the product's own check is 4 units,
        # so >4.0 is a contradiction and the raw line is quoted in the failure detail.
        if ($acceptedDistance -le 0 -or $acceptedDistance -gt 4.0) { $badAcceptedLines.Add($match.Value) }
    }
    $readings['claimRejectedLines'] = $rejected.Count
    $readings['claimAcceptedLines'] = $accepted.Count
    $readings['claimAcceptedDistanceMax'] = $(if ($acceptedDistances.Count -gt 0) { ($acceptedDistances | Measure-Object -Maximum).Maximum } else { $null })
    $readings['claimAcceptedDistanceMin'] = $(if ($acceptedDistances.Count -gt 0) { ($acceptedDistances | Measure-Object -Minimum).Minimum } else { $null })
    $readings['attractLines'] = $attract.Count
    $readings['attractRedirects'] = @($attract | Where-Object { $_.Groups[3].Value -eq 'redirect' }).Count
    $readings['attractFreezes'] = @($attract | Where-Object { $_.Groups[3].Value -eq 'freeze' }).Count
    Add-Check 'ac2-host-rejects' ($rejected.Count -eq 0) ('rejected lines=' + $rejected.Count)
    Add-Check 'ac2-host-accepts' ($accepted.Count -ge 1) ('accepted lines=' + $accepted.Count)
    if ($eligible -gt 0) { Add-Check 'ac1-attract-lines' ($readings['attractRedirects'] -ge 1) ('redirect lines=' + $readings['attractRedirects']) }
    # A-G2: accepted-count and accepted-distance.  ShouldLogCoinClaim emits at most 8 fast claim lines
    # (then one per 5 s), so a 10-coin sweep can only show min(picked, 8) accepted lines; the judge requires
    # at least that, never more than the picked count, and every logged distance inside (0, 4.0].
    $acceptedExpected = if ($piecesA -gt 0) { [Math]::Min([int]$piecesA, 8) } else { 1 }
    $readings['claimAcceptedExpected'] = $acceptedExpected
    $readings['claimLogThrottleNote'] = 'product logs 8 burst claim lines, then one per 5 s'
    Add-Check 'ag2-accepted-lines' ($accepted.Count -ge $acceptedExpected) ('accepted=' + $accepted.Count + ' expected>=' + $acceptedExpected + ' picked=' + $piecesA)
    Add-Check 'ag2-accepted-not-duplicated' ($piecesA -le 0 -or $accepted.Count -le $piecesA) ('accepted=' + $accepted.Count + ' picked=' + $piecesA)
    Add-Check 'ag2-accepted-distance' ($badAcceptedLines.Count -eq 0) ('bad=' + $badAcceptedLines.Count + $(if ($badAcceptedLines.Count -gt 0) { ' raw=' + ($badAcceptedLines -join ' | ') } else { '' }))
    # A-G2 collector criterion (F5-4): every income commit must name the *client* slot as collector.
    # This is what separates a real GREEN (the client's claim paid the coin) from a RED where the host's
    # own magnet collected the coins itself (collector=slot0), independent of counter noise.
    $commits = [regex]::Matches($logText, 'Income commit (\d+): \+(\d+) \(collector=slot(\d+) claim=(\d+)')
    $collectorSlots = @()
    $commitAmount = 0
    foreach ($commit in $commits) {
        $collectorSlots += [int]$commit.Groups[3].Value
        $commitAmount += [int]$commit.Groups[2].Value
    }
    $clientSlot = $null
    if ($null -ne $results['B'] -and $results['B'].Rows.Count -gt 0) { $clientSlot = To-Double (Get-Cell $results['B'].Rows[0] 'slot') }
    $readings['incomeCommits'] = $commits.Count
    $readings['incomeCommitAmount'] = $commitAmount
    $readings['incomeCollectorSlots'] = @($collectorSlots | Sort-Object -Unique)
    $readings['clientSlot'] = $clientSlot
    $wrongCollectors = @($collectorSlots | Where-Object { $null -eq $clientSlot -or $_ -ne [int]$clientSlot })
    Add-Check 'ag2-collector-slot' ($commits.Count -gt 0 -and $wrongCollectors.Count -eq 0) ('commits=' + $commits.Count + ' clientSlot=' + $clientSlot + ' wrong=' + ($wrongCollectors -join ',') + ' slots=' + (@($collectorSlots | Sort-Object -Unique) -join ','))
} else {
    Add-Check 'ac2-host-rejects' $false 'host player.log missing'
    Add-Check 'ac2-host-accepts' $false 'host player.log missing'
    Add-Check 'ag2-accepted-lines' $false 'host player.log missing'
    Add-Check 'ag2-accepted-distance' $false 'host player.log missing'
    Add-Check 'ag2-collector-slot' $false 'host player.log missing'
}
# ---- A-G1: explicit UNCOVERED, never a fabricated agreement rate ----
# The sweep rows carry each coin's shared pose plus the *local* player's pose and the coin's attractSlot.
# They do not carry both peers' pose-slot positions, so a per-slot target-agreement percentage cannot be
# computed from this run.  It is reported as UNCOVERED (with the mover-absent count) instead of being
# turned into a pass rate; the plan already lists cross-process slot agreement as not covered by 2 peers.
$uncovered = @(
    'A-G1: samples carry the local player pose and the coin attractSlot, not both peers pose slots; per-slot target agreement is UNCOVERED, no rate is computed.')
$readings['ag1Uncovered'] = 1
$readings['ag1MoverAbsentCoins'] = $excluded
Write-Output ('PICKUP-SWEEP-ANALYSIS UNCOVERED A-G1 no per-slot peer poses in the sweep rows; moverAbsentCoins=' + $excluded)
$verdict = if ($failures.Count -eq 0) { 'PASS' } else { 'FAIL' }
$outPath = if ($Out) { [IO.Path]::GetFullPath($Out) } else { Join-Path $Run 'pickup-sweep-analysis.json' }
$result = [ordered]@{
    case = 'pickup-sweep-2p'
    verdict = $verdict
    failures = @($failures)
    checks = @($checks)
    coins = @($coinReports)
    readings = $readings
    uncovered = @($uncovered)
    parameters = [ordered]@{ minProjection = $Ac1MinProjection; approachDistance = $Ac1ApproachDistance
        alreadyDistance = $Ac1AlreadyDistance; minDisplacement = $Ac1MinDisplacement
        maxPairSeconds = $Ac1MaxPairSeconds; maxPlayerDrift = $Ac1MaxPlayerDrift; expectedTotal = $SweepExpectedTotal }
    inputs = @(Get-ChildItem -LiteralPath $Run -Recurse -File -Include 'pickup-sweep-*.tsv','alive-*.txt','player.log' |
        ForEach-Object { [ordered]@{ path = $_.FullName; sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash } })
}
[IO.File]::WriteAllText($outPath, ($result | ConvertTo-Json -Depth 8))
Write-Output ('PICKUP-SWEEP-ANALYSIS VERDICT ' + $verdict + ' failures=' + $failures.Count + ' json=' + $outPath)
if ($verdict -ne 'PASS') { exit 1 }
exit 0
