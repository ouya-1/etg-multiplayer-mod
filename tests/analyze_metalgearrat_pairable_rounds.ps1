#requires -Version 7.0
# #283: how many of the authority's complete original invocations a client really paired, and which
# window that count is allowed to use.
#
# Why this exists: #281's C3 pairs A's invocations against the client's product [beamhold] epochs, and
# that count collapsed to 1/8 because B was down 12.9 s into the window (build/lane-281-a1/native-281-r2
# B-product-etgm.log:574 "Player DOWN slot=1"). This script is the fixture-level statistic that does not
# depend on any product feature: it joins the authority's own laser nodes to the client's own replica
# rows by world id and by the same OS clock the peers already share.
#
# Definitions (frozen here so a later run cannot quietly redefine them):
#   round          one complete original invocation the authority kept ("invocations" row, usable=true)
#   node           one real LaserBullet that invocation spawned: worldId + spawnUtcTicks
#   arrival        the client's own row for that id: firstSeenUtcTicks (same OS clock, microsecond ticks)
#   match          arrival in [spawnUtcTicks - 50 ms, spawnUtcTicks + ToleranceSeconds]
#   round strict   every node of the round matched, and the round window is inside the survival window
#   pairable round a strict round; rounds that lost nodes are "partial", not pairable
#   survival window [survivalWindowStartUtcTicks, survivalAliveWindowEndUtcTicks] as published by the
#                  fixture for the local, non-ghost seat; when the older evidence has no survival block
#                  the cutoff falls back to the last replica arrival and the result is marked estimated
#
# Two modes:
#   -SelfTest             self-contained synthetic A/B evidence with hand-computed controls (offline)
#   -Run <runDir>         score a real native run directory (A/ and B/ projectile-instance.json)
#   -Summary <file>       upper bound only, from a preserved summary (no per-id data): a run whose client
#                         saw N distinct ids cannot have paired more than floor(N / nodesPerRound) strict
#                         rounds. That is an upper bound, never a re-run of the pairing itself.
[CmdletBinding()]
param(
    [string]$Run = '',
    [switch]$SelfTest,
    [string]$Summary = '',
    [string]$Out = '',
    # 250 ms. Measured, not guessed: the same-host per-id first-seen join over #68 R1 was
    # 1.997 / 11.520 / 113.626 ms (min / median / max), so the bound is more than 2x the observed max.
    [ValidateRange(0.01, 5.0)][double]$ToleranceSeconds = 0.25,
    [ValidateRange(0, 64)][int]$MinimumPairable = 7,
    [ValidateRange(1, 64)][int]$ExpectedRounds = 8
)
$ErrorActionPreference = 'Stop'
$TicksPerSecond = 10000000.0
$EarlyToleranceTicks = [long](0.05 * $TicksPerSecond)

function Get-Prop {
    param($Object, [string]$Name, $Default = $null)
    if ($null -eq $Object) { return $Default }
    $p = $Object.PSObject.Properties[$Name]
    if ($null -ne $p) { return $p.Value }
    return $Default
}
function To-Long { param($Value, [long]$Default = 0) if ($null -eq $Value) { return $Default }; $t = [string]$Value; if ($t -eq '') { return $Default }; return [long]::Parse($t, [Globalization.CultureInfo]::InvariantCulture) }
function To-Double { param($Value, [double]$Default = 0.0) if ($null -eq $Value) { return $Default }; $t = [string]$Value; if ($t -eq '') { return $Default }; return [double]::Parse($t, [Globalization.CultureInfo]::InvariantCulture) }

# One peer pair -> the pairing score. Both arguments are the parsed projectile-instance.json objects, so
# the offline self-test and a real run go through exactly the same code.
function Measure-PairableRounds {
    param($Authority, $Client, [double]$Tolerance = 0.25)
    $toleranceTicks = [long]($Tolerance * $TicksPerSecond)
    $invocations = @(Get-Prop $Authority 'invocations' @())
    $nodes = @(Get-Prop $Authority 'allLaserNodes' @())
    $clientRows = @(Get-Prop $Client 'remoteProjectiles' @())

    # ---- client arrival table, by world id: the earliest arrival wins ----
    $arrival = @{}
    foreach ($row in $clientRows) {
        $id = To-Long (Get-Prop $row 'id' 0)
        if ($id -le 0) { continue }
        $seen = To-Long (Get-Prop $row 'firstSeenUtcTicks' 0)
        if ($seen -le 0) { continue }
        if (-not $arrival.ContainsKey($id) -or $seen -lt $arrival[$id]) { $arrival[$id] = $seen }
    }

    # ---- survival window: the fixture's own published window, else a stated estimate ----
    $estimated = $false
    # The survival start is kept in its own variable: the per-round window below must not overwrite it,
    # otherwise the published survival.startUtcTicks would silently become the last round's first spawn.
    $survivalStart = To-Long (Get-Prop $Client 'survivalWindowStartUtcTicks' 0)
    $aliveEnd = To-Long (Get-Prop $Client 'survivalAliveWindowEndUtcTicks' 0)
    $clientDeaths = To-Long (Get-Prop $Client 'playerDeaths' 0)
    if ($aliveEnd -le 0) {
        $estimated = $true
        # No survival block (pre-#283 evidence): the last arrival is the only end the client can prove.
        $lastSeen = [long]0
        foreach ($value in $arrival.Values) { if ($value -gt $lastSeen) { $lastSeen = $value } }
        $aliveEnd = $lastSeen
    }

    # ---- rounds ----
    $rounds = [System.Collections.Generic.List[object]]::new()
    $allowed = @{}
    foreach ($invocation in $invocations) {
        if (-not [bool](Get-Prop $invocation 'usable' $false)) { continue }
        $round = To-Long (Get-Prop $invocation 'round' -1)
        if ($round -lt 0) { continue }
        $allowed[$round] = $invocation
    }
    $roundIds = @($allowed.Keys | Sort-Object)
    foreach ($round in $roundIds) {
        $invocation = $allowed[$round]
        $holdFirst = To-Long (Get-Prop $invocation 'holdFirstUtcTicks' 0)
        $holdFrames = To-Double (Get-Prop $invocation 'holdFrames' 0)
        $holdLast = if ($holdFirst -gt 0) { $holdFirst + [long]($holdFrames * $TicksPerSecond / 60.0) } else { 0 }
        $roundNodes = @($nodes | Where-Object { (To-Long (Get-Prop $_ 'round' -1)) -eq $round })
        $matched = 0
        $missing = [System.Collections.Generic.List[long]]::new()
        $firstSpawn = [long]0
        foreach ($node in $roundNodes) {
            $id = To-Long (Get-Prop $node 'worldId' 0)
            $spawn = To-Long (Get-Prop $node 'spawnUtcTicks' 0)
            if ($firstSpawn -le 0 -or ($spawn -gt 0 -and $spawn -lt $firstSpawn)) { $firstSpawn = $spawn }
            $ok = $false
            if ($id -gt 0 -and $arrival.ContainsKey($id) -and $spawn -gt 0) {
                $seen = $arrival[$id]
                $ok = ($seen -ge ($spawn - $EarlyToleranceTicks)) -and ($seen -le ($spawn + $toleranceTicks))
            }
            if ($ok) { $matched++ } else { $missing.Add($id) }
        }
        $nodeCount = $roundNodes.Count
        $roundWindowStart = if ($firstSpawn -gt 0) { $firstSpawn } elseif ($holdFirst -gt 0) { $holdFirst } else { 0 }
        $roundWindowEnd = if ($holdLast -gt 0) { $holdLast } else { $roundWindowStart }
        # A window only cuts a round when the client really published one. The fallback end is the last
        # arrival, which is always earlier than the round's own hold end, so applying it would claim every
        # last round was outside a window that was never measured; the estimated flag carries that caveat.
        $inside = $true
        if (-not $estimated -and $aliveEnd -gt 0 -and $roundWindowEnd -gt 0) { $inside = ($roundWindowEnd -le $aliveEnd) }
        $strict = ($nodeCount -gt 0) -and ($matched -eq $nodeCount) -and $inside
        $rounds.Add([pscustomobject]@{
            round = $round
            nodes = $nodeCount
            matched = $matched
            coverage = if ($nodeCount -gt 0) { [Math]::Round($matched / [double]$nodeCount, 4) } else { 0.0 }
            missingIds = $missing.ToArray()
            windowStartUtcTicks = $roundWindowStart
            windowEndUtcTicks = $roundWindowEnd
            insideSurvival = $inside
            strict = $strict
            partial = ($matched -gt 0) -and (-not $strict)
        })
    }

    $pairable = @($rounds | Where-Object { $_.strict }).Count
    $covered = @($rounds | Where-Object { $_.matched -gt 0 }).Count
    return [pscustomobject]@{
        schema = 1
        toleranceSeconds = $Tolerance
        roundsExpected = $ExpectedRounds
        roundsSeen = $rounds.Count
        pairableRounds = $pairable
        coveredRounds = $covered
        truncatedRounds = [Math]::Max(0, $ExpectedRounds - $pairable)
        survival = [pscustomobject]@{
            startUtcTicks = $survivalStart
            endUtcTicks = $aliveEnd
            playerDeaths = $clientDeaths
            estimated = $estimated
        }
        clientIds = $arrival.Count
        rounds = $rounds.ToArray()
    }
}

function Show-Score {
    param($Score, [string]$Label)
    # When the survival window was never published (estimated), only the end is a measured fact; printing
    # a start there used to read as a reversed window. Keep the two cases visibly different.
    $survivalText = if ([bool]$Score.survival.estimated) { 'estimated-end=' + $Score.survival.endUtcTicks }
        else { [string]$Score.survival.startUtcTicks + '..' + $Score.survival.endUtcTicks }
    $fields = @($Label, $Score.pairableRounds, $Score.roundsExpected, $Score.coveredRounds,
        $Score.truncatedRounds, $Score.clientIds, $survivalText, $Score.survival.estimated)
    Write-Output ("PAIRING {0} pairable={1}/{2} covered={3} truncated={4} clientIds={5} survival={6} estimated={7}" -f $fields)
    foreach ($round in $Score.rounds) {
        $fields = @($Label, $round.round, $round.nodes, $round.matched, $round.coverage,
            $round.insideSurvival, $round.strict, ($round.missingIds -join ','))
        Write-Output ("PAIRING-ROUND {0} round={1} nodes={2} matched={3} coverage={4} inside={5} strict={6} missing=[{7}]" -f $fields)
    }
}

# ---------------------------------------------------------------------------------------------------
# self test: synthetic evidence with hand-computed controls. No run directory and no build directory is
# read, so this half is decidable offline on its own.
# ---------------------------------------------------------------------------------------------------
function New-SyntheticPair {
    param([long]$StartUtc, [int]$RoundCount = 8, [int]$NodesPerRound = 14, [int[]]$DeliveredIds = @())
    $delivered = @{}
    foreach ($id in $DeliveredIds) { $delivered[[long]$id] = $true }
    $nodes = [System.Collections.Generic.List[object]]::new()
    $invocations = [System.Collections.Generic.List[object]]::new()
    $client = [System.Collections.Generic.List[object]]::new()
    $id = 0
    $spawnBase = $StartUtc
    for ($round = 0; $round -lt $RoundCount; $round++) {
        $firstSpawn = [long]0
        for ($n = 0; $n -lt $NodesPerRound; $n++) {
            $id++
            # One spawn per 25 root ticks at 60 fps: 25/60 s apart, exactly the original's cadence.
            $spawn = $spawnBase + [long]($n * $TicksPerSecond * 25.0 / 60.0)
            if ($firstSpawn -eq 0) { $firstSpawn = $spawn }
            $nodes.Add([pscustomobject]@{ round = $round; worldId = [long]$id; spawnUtcTicks = $spawn })
            if ($delivered.ContainsKey([long]$id)) {
                # 12 ms arrival, inside the 250 ms tolerance and non-negative against its spawn.
                $client.Add([pscustomobject]@{
                    id = [long]$id
                    firstSeenUtcTicks = $spawn + [long](0.012 * $TicksPerSecond)
                    firstSeenSeconds = 0.0
                })
            }
        }
        $holdFrames = [double]([Math]::Ceiling($NodesPerRound * 25.0 + 60.0))
        $invocations.Add([pscustomobject]@{
            round = $round
            usable = $true
            nodes = $NodesPerRound
            holdFirstUtcTicks = [long]$firstSpawn
            holdFrames = $holdFrames
        })
        $spawnBase = $spawnBase + [long](($holdFrames + 60.0) * $TicksPerSecond / 60.0)
    }
    return [pscustomobject]@{
        authority = [pscustomobject]@{ invocations = $invocations.ToArray(); allLaserNodes = $nodes.ToArray() }
        client = [pscustomobject]@{ remoteProjectiles = $client.ToArray() }
    }
}

function Invoke-SelfTest {
    $start = [long]639282443000000000
    $script:SelfTestCases = 0
    $script:SelfTestFailures = [System.Collections.Generic.List[string]]::new()
    # A nested function has its own scope, so the counters are script-scoped on purpose.
    function Assert-Case {
        param([string]$Name, [bool]$Ok, [string]$Detail)
        $script:SelfTestCases++
        if (-not $Ok) { $script:SelfTestFailures.Add("${Name}: $Detail") }
    }

    # C1 survivor: every id arrives -> every round strict.
    $pair = New-SyntheticPair -StartUtc $start -DeliveredIds (1..112)
    $score = Measure-PairableRounds -Authority $pair.authority -Client $pair.client -Tolerance 0.25
    Assert-Case 'survivor-8-of-8' ($score.pairableRounds -eq 8 -and $score.truncatedRounds -eq 0) ("pairable=$($score.pairableRounds) truncated=$($score.truncatedRounds)")
    Assert-Case 'survivor-no-estimate' ($score.survival.estimated -eq $true) 'no survival block in synthetic evidence must be reported as estimated'

    # C2 #68 R1 shape: round 0 complete, round 1 eleven of fourteen, nothing after -> strict 1/8.
    $shape = @(1..14) + @(15..25)
    $pair = New-SyntheticPair -StartUtc $start -DeliveredIds $shape
    $score = Measure-PairableRounds -Authority $pair.authority -Client $pair.client -Tolerance 0.25
    Assert-Case 'r1-shape-strict-1-of-8' ($score.pairableRounds -eq 1) ("pairable=$($score.pairableRounds)")
    Assert-Case 'r1-shape-covered-2' ($score.coveredRounds -eq 2) ("covered=$($score.coveredRounds)")
    Assert-Case 'r1-shape-truncated-7' ($score.truncatedRounds -eq 7) ("truncated=$($score.truncatedRounds)")
    Assert-Case 'r1-shape-partial-round-flagged' ([bool]($score.rounds[1].partial)) ("partial=$($score.rounds[1].partial)")

    # C3 #281 r2 shape: two complete rounds then nothing -> strict 2/8.
    $pair = New-SyntheticPair -StartUtc $start -DeliveredIds (1..28)
    $score = Measure-PairableRounds -Authority $pair.authority -Client $pair.client -Tolerance 0.25
    Assert-Case 'r2-shape-strict-2-of-8' ($score.pairableRounds -eq 2 -and $score.coveredRounds -eq 2) ("pairable=$($score.pairableRounds) covered=$($score.coveredRounds)")

    # C4 the same shape, but the client publishes a survival window that closes mid round 1: the
    # complete-but-outside-window round must stop counting, and that is the whole point of a window.
    $pair = New-SyntheticPair -StartUtc $start -DeliveredIds (1..28)
    $pair.client | Add-Member -NotePropertyName survivalAliveWindowEndUtcTicks -NotePropertyValue ([long]($pair.authority.invocations[1].holdFirstUtcTicks - 1)) -Force
    $pair.client | Add-Member -NotePropertyName survivalWindowStartUtcTicks -NotePropertyValue ([long]$start) -Force
    $pair.client | Add-Member -NotePropertyName playerDeaths -NotePropertyValue 1 -Force
    $score = Measure-PairableRounds -Authority $pair.authority -Client $pair.client -Tolerance 0.25
    Assert-Case 'window-cuts-round' ($score.pairableRounds -eq 1) ("pairable=$($score.pairableRounds)")
    Assert-Case 'window-not-estimated' ($score.survival.estimated -eq $false) 'an explicit survival block is not an estimate'
    # Regression control for the survival-start shadowing bug: the published start must be the client's
    # own start, never the last round's first spawn.
    Assert-Case 'window-start-preserved' ($score.survival.startUtcTicks -eq $start) ("start=$($score.survival.startUtcTicks)")

    # C5 negative control: an empty client pairs nothing.
    $pair = New-SyntheticPair -StartUtc $start -DeliveredIds @()
    $score = Measure-PairableRounds -Authority $pair.authority -Client $pair.client -Tolerance 0.25
    Assert-Case 'empty-client-zero' ($score.pairableRounds -eq 0 -and $score.coveredRounds -eq 0) ("pairable=$($score.pairableRounds)")

    # C6 late arrival control: an id that arrives after the tolerance is not a match, even if present.
    $pair = New-SyntheticPair -StartUtc $start -DeliveredIds (1..14)
    $late = $pair.client.remoteProjectiles[0]
    $late.firstSeenUtcTicks = [long]($late.firstSeenUtcTicks + [long](5.0 * $TicksPerSecond))
    $score = Measure-PairableRounds -Authority $pair.authority -Client $pair.client -Tolerance 0.25
    Assert-Case 'late-arrival-not-paired' ($score.pairableRounds -eq 0) ("pairable=$($score.pairableRounds)")

    if ($script:SelfTestFailures.Count -gt 0) {
        foreach ($failure in $script:SelfTestFailures) { Write-Output "SELFTEST-FAIL $failure" }
        throw "self test failed: $($script:SelfTestFailures.Count) of $($script:SelfTestCases)"
    }
    Write-Output "SELFTEST PASS cases=$($script:SelfTestCases) tolerance=$ToleranceSeconds"
}

# ---------------------------------------------------------------------------------------------------
# preserved-summary mode: an upper bound only. Each strict round needs one distinct id per node, so a
# client that saw N ids cannot have paired more than floor(N / nodesPerRound) rounds. This is NOT a
# re-run of the pairing: the per-id timestamps were deleted with the per-peer JSON.
# ---------------------------------------------------------------------------------------------------
function Invoke-SummaryMode {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { throw "summary not found: $Path" }
    $summary = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
    foreach ($name in @($summary.PSObject.Properties.Name)) {
        $entry = $summary.$name
        $a = Get-Prop $entry 'a' $null
        $b = Get-Prop $entry 'b' $null
        if ($null -eq $a -or $null -eq $b) { continue }
        $kept = To-Long (Get-Prop $a 'keptInvocations' 0)
        $nodes = To-Long (Get-Prop $a 'laserNodes' 0)
        if ($kept -le 0 -or $nodes -le 0) { continue }
        $perRound = [Math]::Floor($nodes / [double]$kept)
        $received = To-Long (Get-Prop $b 'remoteReceived' 0)
        $upper = if ($perRound -gt 0) { [Math]::Floor($received / $perRound) } else { 0 }
        $fields = @($name, $kept, $nodes, $perRound, $received, $upper, $kept)
        Write-Output ("SUMMARY-UPPER {0} kept={1} nodes={2} nodesPerRound={3} clientIds={4} upperBoundPairable={5} of {6} (upper bound only; per-id timestamps were deleted)" -f $fields)
    }
}

# ---------------------------------------------------------------------------------------------------
$ran = $false
if ($SelfTest) { Invoke-SelfTest; $ran = $true }
if ($Summary -ne '') { Invoke-SummaryMode -Path $Summary; $ran = $true }
if ($Run -ne '') {
    $runRoot = (Resolve-Path -LiteralPath $Run).Path
    $aPath = Join-Path $runRoot 'A/projectile-instance.json'
    $bPath = Join-Path $runRoot 'B/projectile-instance.json'
    if (-not (Test-Path -LiteralPath $aPath) -or -not (Test-Path -LiteralPath $bPath)) {
        throw "A/B projectile-instance.json missing under $runRoot"
    }
    $authority = Get-Content -LiteralPath $aPath -Raw | ConvertFrom-Json
    $client = Get-Content -LiteralPath $bPath -Raw | ConvertFrom-Json
    $score = Measure-PairableRounds -Authority $authority -Client $client -Tolerance $ToleranceSeconds
    Show-Score -Score $score -Label $runRoot
    if ($Out -eq '') { $Out = Join-Path $runRoot 'pairable-rounds.json' }
    $score | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $Out -Encoding utf8NoBOM
    Write-Output "PAIRING-RESULT file=$Out pairable=$($score.pairableRounds)/$($score.roundsExpected) minimum=$MinimumPairable"
    $ran = $true
    if ($score.pairableRounds -lt $MinimumPairable) { exit 1 }
}
if (-not $ran) { throw 'nothing to do: pass -SelfTest, -Summary <file> or -Run <runDir>' }
