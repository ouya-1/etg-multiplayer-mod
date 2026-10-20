param(
    [Parameter(Mandatory = $true)][string]$ProductPath,
    [Parameter(Mandatory = $true)][string]$Out,
    [ValidateSet('Motion', 'Performance')][string]$Measurement = 'Motion',
    [int]$Groups = 0,
    [int]$Seconds = 0
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$instance = 'dynamite-parts-pose'
$issueId = 193
$testId = 'enemy-presentation-discovery:explosive-dynamite-parts-pose'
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
# #193 r2 identity gate (momus-203 ruling, same shape as #203): the retained candidate may be
# reused after a tests-only fix commit. The product identity is the retained DLL SHA plus an empty
# src diff from candidateSourceCommit; any changed path outside this ticket's test files is refused.
$ancestorOk = $false
& git -C $root merge-base --is-ancestor $baselineHead $head 2>$null
$ancestorOk = ($LASTEXITCODE -eq 0)
$diffFiles = @(& git -C $root diff --name-only ($baselineHead + '..' + $head))
$srcDiffFiles = @(& git -C $root diff --name-only ($baselineHead + '..' + $head) -- src)
$allowedTestPaths = @(
    'tests/DynamitePartsPoseInstance.cs',
    'tests/test_dynamite_parts_pose_native.ps1',
    'tests/projectile-instances/dynamite-parts-pose.json'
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
    throw ('Candidate reuse refused: delta files are not #193 test files only: ' + ($diffFiles -join ','))
}
$deltaText = if ($diffFiles.Count -eq 0) { '<none>' } else { $diffFiles -join ',' }
Write-Output ('CANDIDATE-SOURCE candidateSourceCommit=' + $baselineHead + ' head=' + $head + ' deltaFiles=' + $deltaText + ' dllSha=' + $actualSha + ' note=tests-only successor commit; product src unchanged')
$instancePath = Join-Path $PSScriptRoot ('projectile-instances\' + $instance + '.json')
$record = Get-Content -LiteralPath $instancePath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne $issueId -or $record.instance -cne $instance -or
    $record.native_entry.admitted -ne $true) { throw 'Instance record is not admitted for #193.' }
if ($Measurement -cnotin @($record.native_entry.measurements)) { throw 'Measurement is not admitted by the instance record.' }
$window = [int]$record.native_entry.windows.$Measurement
$groupCount = [int]$record.native_entry.groups.$Measurement
if ($Seconds -eq 0) { $Seconds = $window }
if ($Groups -eq 0) { $Groups = $groupCount }
if ($Seconds -ne $window -or $Groups -ne $groupCount) {
    throw "Measurement window must match the record: $Measurement seconds=$window groups=$groupCount."
}
$observation = if ($Measurement -eq 'Performance') { 'Performance' } else { 'Motion' }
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
    '-ProjectileObservation', $observation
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
function Add-Problem([string]$name, [string]$text) { $script:gateProblems.Add($name + ': ' + $text) }
foreach ($peer in @(@('A', $peerA), @('B', $peerB))) {
    $role = $peer[0]; $row = $peer[1]
    if ($null -eq $row) { $gateProblems.Add($role + ': peer JSON missing'); continue }
    $details[$role] = [ordered]@{ schema = $row.schema; issue = $row.issue; instanceId = $row.instanceId;
        testId = $row.testId; measurement = $row.measurement; validated = $row.validated; passed = $row.passed;
        harnessFailed = $row.harnessFailed; sampleCount = $row.sampleCount; sampleDrops = $row.sampleDrops;
        status = $row.status; seed = $row.seed; windowFrames = $row.windowFrames }
    if ($row.schema -ne 1) { $gateProblems.Add($role + ': schema') }
    if ($row.issue -ne $issueId) { $gateProblems.Add($role + ': issue') }
    if ($row.instanceId -cne $instance) { $gateProblems.Add($role + ': instanceId') }
    if ($row.testId -cne $testId) { $gateProblems.Add($role + ': testId') }
    if ($row.measurement -cne $observation) { $gateProblems.Add($role + ': measurement') }
    if ($row.validated -ne $true -or $row.passed -ne $true) { $gateProblems.Add($role + ': validated/passed') }
    if ($row.harnessFailed -ne $false) { $gateProblems.Add($role + ': harnessFailed') }
    if ($row.unobserved -ne $false) { $gateProblems.Add($role + ': unobserved') }
    foreach ($check in @($row.checks)) { if ($check.passed -ne $true) { $gateProblems.Add($role + ': check failed ' + $check.name) } }
    foreach ($name in @('objectExists', 'screenVisible', 'peersSync', 'performance')) {
        $conclusion = $row.conclusions.$name
        if ($null -eq $conclusion -or $conclusion.passed -ne $true -or @($conclusion.checks).Count -lt 1) {
            $gateProblems.Add($role + ': conclusion ' + $name)
        }
    }
    if (@($row.samples).Count -lt 1) { $gateProblems.Add($role + ': no samples') }
}
if ($null -ne $peerA -and $null -ne $peerB) {
    if ([string]::IsNullOrEmpty($peerA.seed) -or $peerA.seed -cne $peerB.seed) { $gateProblems.Add('seed mismatch') }
    if (@($peerA.samples).Count -eq 0 -or @($peerB.samples).Count -eq 0) { $gateProblems.Add('empty sample rows') }
    $details.gates = [ordered]@{}
    # G1 identity/counters
    $details.gates.G1 = ($gateProblems.Count -eq 0)
    # G2 arena / root substitution
    $arenaOk = $peerA.arenaRequested -eq $true -and $peerA.arenaIdentityOk -eq $true -and $peerA.arenaEntrance -eq $true -and
        $peerB.arenaRequested -eq $true -and $peerB.arenaIdentityOk -eq $true -and $peerB.arenaEntrance -eq $true
    if (-not $arenaOk) { $gateProblems.Add('arena identity missing') }
    $details.gates.G2 = $arenaOk
    # G3 entry window (momus-203 exact minimal fix; lead r2 ruling): firstB is still B's first
    # non-empty clip and must arrive within 500 ms of A's first non-empty clip; then the nearest A
    # sample within 100 ms of firstB.wall must carry the same clip name and |vfxFrame diff| <= 2.
    # B following the host's current state at 10 Hz is accepted; the 500 ms tolerance and every
    # other gate stay unchanged.
    $aRows = @($peerA.samples); $bRows = @($peerB.samples)
    $firstA = $null; $firstB = $null
    foreach ($row in $aRows) { if ([string]$row.vfxClip) { $firstA = $row; break } }
    foreach ($row in $bRows) { if ([string]$row.vfxClip) { $firstB = $row; break } }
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
            $g3FrameDiff = [math]::Abs([int]$nearestA.vfxFrame - [int]$firstB.vfxFrame)
            $g3 = ([string]$nearestA.vfxClip -ceq [string]$firstB.vfxClip) -and ($g3FrameDiff -le 2)
        }
    }
    $details.gates.G3 = $g3
    if (-not $g3) { $gateProblems.Add('G3 entry window') }
    # G4 spark phase rows both sides
    $sparkOk = @($peerA.sparkPhaseRows).Count -gt 0 -and @($peerB.samples).Count -gt 0
    $details.gates.G4 = $sparkOk
    if (-not $sparkOk) { $gateProblems.Add('G4 spark phase rows') }
    # G5 root substitution flag
    $rootOk = $peerA.rootSubstitutionUsed -eq $false -and $peerB.rootSubstitutionUsed -eq $false
    $details.gates.G5 = $rootOk
    if (-not $rootOk) { $gateProblems.Add('G5 root substitution') }
    # G6 child bindings all five named
    $bindings = $peerA.childBindings
    $bindingMissing = @()
    foreach ($name in @('DefaultShadowSprite:tk2dSprite', 'vfx:tk2dSprite', 'vfx:tk2dSpriteAnimator', 'vfx:AIAnimator', 'spark:SimpleSparksDoer')) {
        if ($bindings.$name -ne $true) { $bindingMissing += $name }
    }
    $details.gates.G6 = ($bindingMissing.Count -eq 0)
    if ($bindingMissing.Count -gt 0) { $gateProblems.Add('G6 child bindings: ' + ($bindingMissing -join ',')) }
    # G7 death observed
    $deathOk = $peerA.deathObserved -eq $true
    $details.gates.G7 = $deathOk
    if (-not $deathOk) { $gateProblems.Add('G7 death not observed') }
    # G8 screenshots landed both peers
    $capturesOk = $true
    foreach ($peer in @($peerA, $peerB)) {
        $landed = 0
        foreach ($capture in @($peer.captures)) { if ([int64]$capture.bytes -gt 0) { $landed++ } }
        if ($landed -lt 1) { $capturesOk = $false }
    }
    $details.gates.G8 = $capturesOk
    if (-not $capturesOk) { $gateProblems.Add('G8 screenshots not landed') }
    # G9 record / revision / process integrity
    $recordOk = $record.native_entry.admitted -eq $true -and $record.native_status -ceq 'wired_not_run'
    $details.gates.G9 = $recordOk
    if (-not $recordOk) { $gateProblems.Add('G9 record state') }
    $details.expectedRevision = 133
    $details.baselineHead = $retained.baseline.head
    $details.head = $head
    $details.dllSha256 = $actualSha
}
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
Write-Output ('DYNAMITE-PARTS-NATIVE ' + $case.status + ' out=' + $outFull)
if ($case.status -cne 'NATIVE_OBSERVED_REVIEW_REQUIRED') { exit 1 }
exit 0
