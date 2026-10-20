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
$instance = 'coal-parts-pose'
$issueId = 196
$testId = 'enemy-presentation-discovery:coal-parts-pose'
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
# Candidate identity gate (same shape as #203/#193): the retained candidate may be reused after
# tests-only successor commits. The product identity is the retained DLL SHA plus an empty src diff;
# any changed path outside the #196 (or its #193 test precursors) test files is refused.
$ancestorOk = $false
& git -C $root merge-base --is-ancestor $baselineHead $head 2>$null
$ancestorOk = ($LASTEXITCODE -eq 0)
$diffFiles = @(& git -C $root diff --name-only ($baselineHead + '..' + $head))
$srcDiffFiles = @(& git -C $root diff --name-only ($baselineHead + '..' + $head) -- src)
$allowedTestPaths = @(
    'tests/CoalPartsPoseInstance.cs',
    'tests/test_coal_parts_pose_native.ps1',
    'tests/projectile-instances/coal-parts-pose.json',
    'tests/DynamitePartsPoseInstance.cs',
    'tests/test_dynamite_parts_pose_native.ps1'
)
$testsOnly = $true
foreach ($file in $diffFiles) { if ($allowedTestPaths -cnotcontains $file) { $testsOnly = $false } }
if (-not $ancestorOk) {
    throw ('Candidate baseline.head ' + $baselineHead + ' is not an ancestor of HEAD ' + $head + '.')
}
if ($srcDiffFiles.Count -gt 0) {
    throw ('Candidate reuse refused: product src changed since candidateSourceCommit: ' + ($srcDiffFiles -join ','))
}
if (-not $testsOnly) {
    throw ('Candidate reuse refused: delta files are not #196 test files only: ' + ($diffFiles -join ','))
}
$deltaText = if ($diffFiles.Count -eq 0) { '<none>' } else { $diffFiles -join ',' }
Write-Output ('CANDIDATE-SOURCE candidateSourceCommit=' + $baselineHead + ' head=' + $head + ' deltaFiles=' + $deltaText + ' dllSha=' + $actualSha + ' note=tests-only successor commit; product src unchanged')
$instancePath = Join-Path $PSScriptRoot ('projectile-instances\' + $instance + '.json')
$record = Get-Content -LiteralPath $instancePath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne $issueId -or $record.instance -cne $instance -or
    $record.native_entry.admitted -ne $true) { throw 'Instance record is not admitted for #196.' }
if ($Measurement -cnotin @($record.native_entry.measurements)) { throw 'Measurement is not admitted by the instance record.' }
if ([int]$record.native_entry.record_size_bytes -ne 55 -or [int]$record.native_entry.max_records -ne 21 -or
    [int]$record.native_entry.frame_offset -ne 49 -or [int]$record.native_entry.seq_offset -ne 51) {
    throw 'Instance record layout must be RecordSize=55 / MaxRecords=21 / frame@49 / seq@51.'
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
    '-RoleCount', '2', '-DifferentCharacters',
    '-ClockSource', 'product', '-CameraView', 'room',
    '-GraphicsBackend', 'native', '-GraphicsThreading', 'default',
    '-ScreenshotCapture', 'unity', '-TimeoutSeconds', '600',
    '-ProjectileSeconds', $Seconds.ToString(), '-ProjectileCount', $Groups.ToString(),
    '-ProjectileObservation', 'Motion'
)
$runnerLog = Join-Path $outFull 'runner.log'
$runnerExit = 0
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
        harnessFailed = $row.harnessFailed; sampleCount = $row.sampleCount; sampleDrops = $row.sampleDrops;
        status = $row.status; seed = $row.seed; windowFrames = $row.windowFrames;
        # evidence-only transparency: actor-wide non-root animator count (the ticket's closing
        # judgement uses the bound eyes subtree count, expected exactly 1).
        actorChildAnimatorCount = $row.child.actorChildAnimatorCount;
        boundChildAnimatorCount = $row.child.childAnimatorCount }
    if ($row.schema -ne 1) { $gateProblems.Add($role + ': schema') }
    if ($row.issue -ne $issueId) { $gateProblems.Add($role + ': issue') }
    if ($row.instanceId -cne $instance) { $gateProblems.Add($role + ': instanceId') }
    if ($row.testId -cne $testId) { $gateProblems.Add($role + ': testId') }
    if ($row.measurement -cne 'Motion') { $gateProblems.Add($role + ': measurement') }
    if ($row.validated -ne $true -or $row.passed -ne $true) { $gateProblems.Add($role + ': validated/passed') }
    if ($row.harnessFailed -ne $false) { $gateProblems.Add($role + ': harnessFailed') }
    if ($row.unobserved -ne $false) { $gateProblems.Add($role + ': unobserved') }
    foreach ($check in @($row.checks)) { if ($check.passed -ne $true) { $gateProblems.Add($role + ': check failed ' + $check.name) } }
    foreach ($name in @('objectExists', 'childPhase', 'peersSync')) {
        $conclusion = $row.conclusions.$name
        if ($null -eq $conclusion -or $conclusion.passed -ne $true -or @($conclusion.checks).Count -lt 1) {
            $gateProblems.Add($role + ': conclusion ' + $name)
        }
    }
    if ([int]$row.recordSize -ne 55 -or [int]$row.maxRecords -ne 21) {
        $gateProblems.Add($role + ': record layout (must publish recordSize=55/maxRecords=21)')
    }
    if (@($row.samples).Count -lt 1) { $gateProblems.Add($role + ': no samples') }
}
$details.gates = [ordered]@{}
$details.gates.G1 = ($gateProblems.Count -eq 0)
$arenaOk = $peerA.arenaRequested -eq $true -and $peerA.arenaIdentityOk -eq $true -and $peerA.arenaEntrance -eq $true -and
    $peerB.arenaRequested -eq $true -and $peerB.arenaIdentityOk -eq $true -and $peerB.arenaEntrance -eq $true
if (-not $arenaOk) { $gateProblems.Add('arena identity missing') }
$details.gates.G2 = $arenaOk
# G3 entry window: first B non-empty eyes clip must arrive within 500 ms of A's first non-empty
# eyes clip; the nearest A sample within 100 ms of that B wall must agree on the clip name and frame.
$aRows = @($peerA.samples); $bRows = @($peerB.samples)
$firstA = $null; $firstB = $null
foreach ($row in $aRows) { if ([string]$row.eyesClip) { $firstA = $row; break } }
foreach ($row in $bRows) { if ([string]$row.eyesClip) { $firstB = $row; break } }
$g3 = $false
if ($null -ne $firstA -and $null -ne $firstB) {
    $g3Delta = [double]$firstB.wallMs - [double]$firstA.wallMs
    $nearestA = $null
    $nearestDelta = [double]::MaxValue
    foreach ($row in $aRows) {
        $d = [math]::Abs([double]$row.wallMs - [double]$firstB.wallMs)
        if ($d -le 100 -and $d -lt $nearestDelta) { $nearestA = $row; $nearestDelta = $d }
    }
    if ($g3Delta -le 500 -and $null -ne $nearestA) {
        $g3FrameDiff = [math]::Abs([int]$nearestA.eyesFrame - [int]$firstB.eyesFrame)
        $g3 = ([string]$nearestA.eyesClip -ceq [string]$firstB.eyesClip) -and ($g3FrameDiff -le 2)
    }
}
$details.gates.G3 = $g3
if (-not $g3) { $gateProblems.Add('G3 entry window') }
# G4 child identity: exactly one independent child animator, path ends with /eyes, both components.
$aChildPath = [string]$peerA.child.childPath
$childPathOk = $aChildPath -like '*/eyes' -or $aChildPath -ceq 'eyes'
$childOk = $peerA.child.childAnimatorCount -eq 1 -and $peerA.child.components.eyesSprite -eq $true -and
    $peerA.child.components.eyesSpriteAnimator -eq $true -and $childPathOk
$childBOk = $peerB.child.childAnimatorCount -eq 1 -and $peerB.child.components.eyesSprite -eq $true -and
    $peerB.child.components.eyesSpriteAnimator -eq $true
$details.gates.G4 = ($childOk -and $childBOk)
if (-not ($childOk -and $childBOk)) { $gateProblems.Add('G4 child identity') }
# G5 FlameOn: the native damage path must have played a real eyes clip and the client must have
# applied at least one resolved eyes record.
$flameOk = $null -ne $peerA.flameOn -and [string]$peerA.flameOn.playedClipName -and
    [int64]$peerB.counters.clipResolved -gt 0 -and [int64]$peerB.counters.applied -gt 0
# FlameOn frame check: the first A combat sample carrying the played clip and the nearest B sample
# with the same clip within 500 ms must agree within |frame diff| <= 2 (the frame field added at
# offset 49 is the transmitted truth; the 500 ms window is unchanged).
if ($flameOk) {
    $flameClip = [string]$peerA.flameOn.playedClipName
    $aFlame = $null
    foreach ($row in @($peerA.samples)) {
        if ([string]$row.phase -ceq 'combat' -and [string]$row.eyesClip -ceq $flameClip) { $aFlame = $row; break }
    }
    if ($null -eq $aFlame) { $flameOk = $false }
    else {
        $bFlame = $null
        $bestDelta = [double]::MaxValue
        foreach ($row in @($peerB.samples)) {
            if ([string]$row.eyesClip -cne $flameClip) { continue }
            $d = [math]::Abs([double]$row.wallMs - [double]$aFlame.wallMs)
            if ($d -le 500 -and $d -lt $bestDelta) { $bFlame = $row; $bestDelta = $d }
        }
        $flameOk = $null -ne $bFlame -and
            ([math]::Abs([int]$bFlame.eyesFrame - [int]$aFlame.eyesFrame) -le 2)
    }
}
$details.gates.G5 = $flameOk
if (-not $flameOk) { $gateProblems.Add('G5 flameOn eyes clip') }
# G6 death: the native lethal path was observed and OnPreDeath hid the eyes child.
$deathOk = $peerA.deathObserved -eq $true
if ($deathOk) {
    $hid = $false
    foreach ($check in @($peerA.checks)) {
        if ([string]$check.name -like '*OnPreDeath hid the eyes child*' -and $check.passed -eq $true) { $hid = $true }
    }
    $deathOk = $hid
}
$details.gates.G6 = $deathOk
if (-not $deathOk) { $gateProblems.Add('G6 death eyes hidden') }
# G7 root substitution must never be used (0x10 cannot stand in for the eyes phase).
$rootOk = $peerA.rootSubstitutionUsed -eq $false -and $peerB.rootSubstitutionUsed -eq $false -and
    $peerA.flameOn.statusZeroEightBUsed -eq $false
$details.gates.G7 = $rootOk
if (-not $rootOk) { $gateProblems.Add('G7 root substitution') }
# G8 real screenshots landed on both peers.
$capturesOk = $true
foreach ($peer in @($peerA, $peerB)) {
    $landed = 0
    foreach ($capture in @($peer.captures)) { if ([int64]$capture.bytes -gt 0) { $landed++ } }
    if ($landed -lt 1) { $capturesOk = $false }
}
$details.gates.G8 = $capturesOk
if (-not $capturesOk) { $gateProblems.Add('G8 screenshots not landed') }
# G9 record / revision / process integrity.
$recordOk = $record.native_entry.admitted -eq $true -and
    ($record.native_status -ceq 'wired_not_run' -or $record.native_status -ceq 'native_passed') -and
    [int]$details.A.windowFrames -gt 0
$details.gates.G9 = $recordOk
if (-not $recordOk) { $gateProblems.Add('G9 record state') }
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
        candidateDeltaFiles = $diffFiles; srcDiffFiles = $srcDiffFiles;
        note = 'tests-only successor commit; product src unchanged (identityFence src rows unchanged)' }
    gates = $details.gates
    problems = $gateProblems
    details = $details
    out = $outFull
    stamp = $stamp
    result = $null
}
$casePath = Join-Path $outFull 'case-result.json'
$case | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $casePath -Encoding utf8
Write-Output ('COAL-PARTS-NATIVE ' + $case.status + ' out=' + $outFull)
if ($case.status -cne 'NATIVE_OBSERVED_REVIEW_REQUIRED') { exit 1 }
exit 0
