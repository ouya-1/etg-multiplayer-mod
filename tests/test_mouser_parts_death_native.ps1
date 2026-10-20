param(
    [Parameter(Mandatory = $true)][string]$ProductPath,
    [Parameter(Mandatory = $true)][string]$Out,
    [ValidateSet('Motion')][string]$Measurement = 'Motion',
    [int]$Groups = 0,
    [int]$Seconds = 0
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$instance = 'mouser-parts-death'
$issueId = 205
$testId = 'enemy-presentation-discovery:mouser-parts-death'
$workspace = [IO.Path]::GetFullPath((Join-Path $root 'build'))
$outFull = [IO.Path]::GetFullPath($Out)
if (-not $outFull.StartsWith($workspace + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Out must be a fresh build child directory.'
}
if (Test-Path -LiteralPath $outFull) { throw 'Out already exists (the native window never reuses an output).' }
$ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($outFull))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Out ancestor is a reparse point.' }
    $ancestor = $ancestor.Parent
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing EtG detected; nothing stopped or launched.' }
$product = (Resolve-Path -LiteralPath $ProductPath).Path
if (-not (Test-Path -LiteralPath $product -PathType Leaf)) { throw 'Candidate product DLL is missing.' }
$productDir = Split-Path -Parent $product
$resultPath = Join-Path $productDir 'result.json'
if (-not (Test-Path -LiteralPath $resultPath -PathType Leaf)) { throw 'Candidate result.json is missing next to ProductPath.' }
$retained = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
if ($retained.ok -ne $true -or $retained.stage -cne 'compiled' -or
    $retained.retained.state -cne 'RETAINED' -or $retained.retained.path -cne $product) {
    throw 'Candidate result.json is not a retained compiled candidate for this ProductPath.'
}
$actualSha = (Get-FileHash -LiteralPath $product -Algorithm SHA256).Hash.ToUpperInvariant()
if ($actualSha -cne $retained.retained.sha256.ToUpperInvariant()) { throw 'Candidate DLL SHA256 does not match result.json.' }
$baselineHead = [string]$retained.baseline.head
$head = (& git -C $root rev-parse HEAD).Trim()
& git -C $root merge-base --is-ancestor $baselineHead $head 2>$null
if ($LASTEXITCODE -ne 0) { throw ('Candidate baseline.head ' + $baselineHead + ' is not an ancestor of HEAD ' + $head + '.') }
$diffFiles = @(& git -C $root diff --name-only ($baselineHead + '..' + $head))
$srcDiffFiles = @(& git -C $root diff --name-only ($baselineHead + '..' + $head) -- src)
$allowedTestPaths = @(
    'tests/RealPlayMouserPartsDeathInstance.cs',
    'tests/test_mouser_parts_death_native.ps1',
    'tests/projectile-instances/mouser-parts-death.json',
    'tests/RealPlayProbe.cs',
    'tests/run_real_play_probe.ps1',
    'tests/RealPlayProjectileInstanceArena.cs',
    'tests/ProjectileInstanceArenaTests.cs',
    'tests/EnemyShardFxWireTests.cs',
    'tests/test_enemy_shard_fx_wire.ps1'
)
$testsOnly = $true
foreach ($file in $diffFiles) { if ($allowedTestPaths -cnotcontains $file) { $testsOnly = $false } }
if ($srcDiffFiles.Count -gt 0) {
    throw ('Candidate reuse refused: product src changed since candidateSourceCommit: ' + ($srcDiffFiles -join ','))
}
if (-not $testsOnly) {
    throw ('Candidate reuse refused: delta files are not #205 test files only: ' + ($diffFiles -join ','))
}
$deltaText = if ($diffFiles.Count -eq 0) { '<none>' } else { $diffFiles -join ',' }
Write-Output ('CANDIDATE-SOURCE candidateSourceCommit=' + $baselineHead + ' head=' + $head + ' deltaFiles=' + $deltaText + ' dllSha=' + $actualSha)
$instancePath = Join-Path $PSScriptRoot ('projectile-instances\' + $instance + '.json')
$record = Get-Content -LiteralPath $instancePath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne $issueId -or $record.instance -cne $instance -or
    $record.native_entry.admitted -ne $true) { throw 'Instance record is not admitted for #205.' }
if ($Measurement -cnotin @($record.native_entry.measurements)) { throw 'Measurement is not admitted by the instance record.' }
if ([int]$record.native_entry.record_size_bytes -ne 24 -or [int]$record.native_entry.max_records -ne 48 -or
    [int]$record.native_entry.header_size -ne 8) {
    throw 'Instance record layout must be RecordSize=24 / MaxRecords=48 / Header=8.'
}
$window = [int]$record.native_entry.windows.$Measurement
$groupCount = [int]$record.native_entry.groups.$Measurement
if ($Seconds -eq 0) { $Seconds = $window }
if ($Groups -eq 0) { $Groups = $groupCount }
if ($Seconds -ne $window -or $Groups -ne $groupCount) {
    throw "Measurement window must match the record: $Measurement seconds=$window groups=$groupCount."
}
$null = New-Item -ItemType Directory -Path $outFull
$nativeOut = Join-Path $outFull 'native'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmssZ'
$runnerArgs = @(
    '-LaunchGame', '-UserAuthorizedLive', '-SaveProtectionWaived',
    '-ProductPath', $product,
    '-ProjectileInstance', $instance,
    '-ProjectileInstanceArena',
    '-ProjectileFrameRate', '60',
    '-OutputDirectory', $nativeOut,
    '-RoleCount', '2', '-DifferentCharacters', '-Seed', '205205',
    '-ClockSource', 'product', '-CameraView', 'room',
    '-GraphicsBackend', 'native', '-GraphicsThreading', 'default',
    '-ScreenshotCapture', 'unity', '-TimeoutSeconds', '360',
    '-ProjectileSeconds', $Seconds.ToString(), '-ProjectileCount', $Groups.ToString(),
    '-ProjectileObservation', 'Motion'
)
$runnerLog = Join-Path $outFull 'runner.log'
& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') @runnerArgs *> $runnerLog
$runnerExit = $LASTEXITCODE
$remaining = @(Get-Process -Name EtG -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
function Read-Peer([string]$role) {
    $path = Join-Path $nativeOut ($role + '\projectile-instance.json')
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $null }
    return Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
}
$peerA = Read-Peer 'A'
$peerB = Read-Peer 'B'
$gateProblems = New-Object System.Collections.Generic.List[string]
$details = [ordered]@{}
foreach ($peer in @(@('A', $peerA), @('B', $peerB))) {
    $role = $peer[0]; $row = $peer[1]
    if ($null -eq $row) { $gateProblems.Add($role + ': peer JSON missing'); continue }
    $details[$role] = [ordered]@{ schema = $row.schema; issue = $row.issue; instanceId = $row.instanceId;
        testId = $row.testId; measurement = $row.measurement; validated = $row.validated; passed = $row.passed;
        harnessFailed = $row.harnessFailed; sampleCount = $row.shardRowCount; status = $row.status; seed = $row.seed;
        windowFrames = $row.windowFrames; recordSize = $row.recordSize; maxRecords = $row.maxRecords;
        headerSize = $row.headerSize; counters = $row.counters; prefabScan = $row.prefabScan; rounds = $row.rounds }
    if ($row.schema -ne 1) { $gateProblems.Add($role + ': schema') }
    if ($row.issue -ne $issueId) { $gateProblems.Add($role + ': issue') }
    if ($row.instanceId -cne $instance) { $gateProblems.Add($role + ': instanceId') }
    if ($row.testId -cne $testId) { $gateProblems.Add($role + ': testId') }
    if ($row.measurement -cne 'Motion') { $gateProblems.Add($role + ': measurement') }
    if ($row.validated -ne $true -or $row.passed -ne $true) { $gateProblems.Add($role + ': validated/passed') }
    if ($row.harnessFailed -ne $false) { $gateProblems.Add($role + ': harnessFailed') }
    if ($row.unobserved -ne $false) { $gateProblems.Add($role + ': unobserved') }
    if ($row.localScriptDriven -ne $false) { $gateProblems.Add($role + ': localScriptDriven') }
    foreach ($check in @($row.checks)) { if ($check.passed -ne $true) { $gateProblems.Add($role + ': check failed ' + $check.name) } }
    foreach ($name in @('objectExists', 'childPhase', 'peersSync')) {
        $conclusion = $row.conclusions.$name
        if ($null -eq $conclusion -or $conclusion.passed -ne $true -or @($conclusion.checks).Count -lt 1) {
            $gateProblems.Add($role + ': conclusion ' + $name)
        }
    }
    if ([int]$row.recordSize -ne 24 -or [int]$row.maxRecords -ne 48 -or [int]$row.headerSize -ne 8) {
        $gateProblems.Add($role + ': record layout (must publish 24/48/8)')
    }
    if (@($row.shardRows).Count -lt 1) { $gateProblems.Add($role + ': no shard rows') }
}
$details.gates = [ordered]@{}
$details.gates.A1 = ($gateProblems.Count -eq 0)
$arenaOk = $peerA.arenaRequested -eq $true -and $peerA.arenaIdentityOk -eq $true -and $peerA.arenaEntrance -eq $true -and
    $peerB.arenaRequested -eq $true -and $peerB.arenaIdentityOk -eq $true -and $peerB.arenaEntrance -eq $true
if (-not $arenaOk) { $gateProblems.Add('arena identity missing') }
$details.gates.A2 = $arenaOk
# A3: the additive 0x1B channel itself (counters, no root substitution, bounded replay).
$channelOk = [int64]$peerA.counters.captured -ge 3 -and [int64]$peerA.counters.sent -ge 1 -and
    [int64]$peerB.counters.received -gt 0 -and
    [int64]$peerB.counters.replays -eq [int64]$peerB.counters.received -and
    [int64]$peerB.counters.missing -eq 0 -and [int64]$peerB.counters.dropped -eq 0 -and
    [int64]$peerB.counters.invalid -eq 0 -and [int64]$peerB.counters.replayFrameMax -le 30 -and
    $peerA.rootSubstitutionUsed -eq $false -and $peerB.rootSubstitutionUsed -eq $false -and
    $peerA.behaviorStateMachinePumped -eq $false
$details.gates.A3 = $channelOk
if (-not $channelOk) { $gateProblems.Add('A3 shard channel/replay counters') }
# A4: D1 helmet N/A-with-proof from the live prefab scan.
$scan = $peerA.prefabScan
$d1Ok = $null -ne $scan -and [int]$scan.helmetControllerCount -eq 0 -and
    [int]$scan.childGameObjectCount -eq 0 -and $scan.spawnShardsOnDeath -eq $true -and
    [int]$scan.shardClustersLength -eq 1 -and [int]$scan.minFromCluster -eq 1 -and
    [int]$scan.maxFromCluster -eq 2 -and @($scan.shardNames).Count -ge 1 -and
    ($scan.shardAnimatorPresent -eq $false) -and ($scan.shardPlayAnimationOnTrigger -eq $false)
$details.gates.A4 = $d1Ok
if (-not $d1Ok) { $gateProblems.Add('A4 D1 helmet N/A-with-proof / resource-card bounds') }
# A5: three death rounds, every round produced 1..2 shards; B per-round count equals A's.
$aRounds = @($peerA.rounds)
$roundsOk = $aRounds.Count -eq 3
$totalA = 0
foreach ($round in $aRounds) {
    $count = [int]$round.shardCount
    $totalA += $count
    if ($round.spawned -ne $true -or $round.deathObserved -ne $true -or $count -lt 1 -or $count -gt 2) { $roundsOk = $false }
}
$bRows = @($peerB.shardRows)
$bCount = $bRows.Count
$bCountsOk = $roundsOk -and ($bCount -eq $totalA)
if ($bCountsOk) {
    foreach ($round in $aRounds) {
        $winStart = [double]$round.deathWallMs
        $winEnd = $winStart + 2500
        $inWindow = 0
        foreach ($row in $bRows) {
            $wall = [double]$row.wallMs
            if ($wall -ge $winStart -and $wall -le $winEnd) { $inWindow++ }
        }
        if ($inWindow -ne [int]$round.shardCount) { $bCountsOk = $false }
    }
}
$details.gates.A5 = $bCountsOk
if (-not $bCountsOk) { $gateProblems.Add('A5 per-round shard count match (A total=' + $totalA + ', B=' + $bCount + ')') }
# A6: 500 ms first-visible window per round, real visibility + camera viewport, position match.
$timingOk = $bCount -gt 0
$visibleOk = $false
$viewportOk = $false
foreach ($row in $bRows) {
    if ($row.visible -eq $true) { $visibleOk = $true }
    if ($row.cameraInViewport -eq $true) { $viewportOk = $true }
}
foreach ($round in $aRounds) {
    if ([double]$round.firstShardWallMs -le 0) { $timingOk = $false; continue }
    $bFirst = $null
    $winStart = [double]$round.deathWallMs
    $winEnd = $winStart + 2500
    foreach ($row in $bRows) {
        $wall = [double]$row.wallMs
        if ($wall -lt $winStart -or $wall -gt $winEnd) { continue }
        if ($null -eq $bFirst -or $wall -lt $bFirst) { $bFirst = $wall }
    }
    if ($null -eq $bFirst -or ($bFirst - [double]$round.firstShardWallMs) -gt 500) { $timingOk = $false }
}
$positionOk = $true
foreach ($row in $bRows) {
    $bWall = [double]$row.wallMs
    $nearest = $null
    $best = [double]::MaxValue
    foreach ($aRow in @($peerA.shardRows)) {
        $d = [math]::Abs([double]$aRow.wallMs - $bWall)
        if ($d -le 120 -and $d -lt $best) { $nearest = $aRow; $best = $d }
    }
    if ($null -eq $nearest) { $positionOk = $false; continue }
    if ([math]::Abs([double]$row.x - [double]$nearest.x) -gt 0.5 -or
        [math]::Abs([double]$row.y - [double]$nearest.y) -gt 0.5) { $positionOk = $false }
}
$timingGate = $timingOk -and $visibleOk -and $viewportOk -and $positionOk
$details.gates.A6 = $timingGate
if (-not $timingGate) { $gateProblems.Add('A6 visible/timing/position gate') }
$details.gates.A7 = ($peerA.rootSubstitutionUsed -eq $false -and $peerB.rootSubstitutionUsed -eq $false)
if (-not $details.gates.A7) { $gateProblems.Add('A7 root substitution used') }
$capturesOk = $true
foreach ($peer in @($peerA, $peerB)) {
    $landed = 0
    foreach ($capture in @($peer.captures)) { if ([int64]$capture.bytes -gt 0) { $landed++ } }
    if ($landed -lt 1) { $capturesOk = $false }
}
$details.gates.A8 = $capturesOk
if (-not $capturesOk) { $gateProblems.Add('A8 screenshots not landed') }
$recordOk = $record.native_entry.admitted -eq $true -and
    ($record.native_status -ceq 'wired_not_run' -or $record.native_status -ceq 'native_passed') -and
    [int]$details.A.windowFrames -gt 0 -and [int]$details.B.windowFrames -gt 0
$details.gates.A9 = $recordOk
if (-not $recordOk) { $gateProblems.Add('A9 record state') }
$details.expectedRevision = 133
$details.baselineHead = $baselineHead
$details.head = $head
$details.dllSha256 = $actualSha
$case = [ordered]@{
    status = if ($runnerExit -ne 0 -or $gateProblems.Count -gt 0) { 'FAIL_NATIVE' } else { 'NATIVE_OBSERVED_REVIEW_REQUIRED' }
    issue = $issueId
    instance = $instance
    measurement = $Measurement
    groups = $Groups
    seconds = $Seconds
    runnerExit = $runnerExit
    remainingGamePids = $remaining
    candidate = [ordered]@{ productPath = $product; dllSha256 = $actualSha;
        candidateSourceCommit = $baselineHead; baselineHead = $baselineHead; head = $head;
        candidateDeltaFiles = $diffFiles; srcDiffFiles = $srcDiffFiles }
    gates = $details.gates
    problems = $gateProblems
    details = $details
    out = $outFull
    stamp = $stamp
}
$casePath = Join-Path $outFull 'case-result.json'
$case | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $casePath -Encoding utf8
Write-Output ('MOUSER-PARTS-NATIVE ' + $case.status + ' out=' + $outFull)
if ($case.status -cne 'NATIVE_OBSERVED_REVIEW_REQUIRED') { exit 1 }
exit 0
