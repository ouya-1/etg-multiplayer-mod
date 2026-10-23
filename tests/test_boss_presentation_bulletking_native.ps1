#requires -Version 7.0
# #77: the original Bullet King entrance, the toadie's own hit/cry branches and the manual death
# show with the throne, the serial explosions and the "bullet king light" copies. The driver
# (tests/RealPlayBossPresentationBulletKing.cs) triggers the original components and reads their own
# state; this wrapper only freezes inputs, composes the two native axes and validates the receipts.
#
# Offline gate:  -ValidateOnly  (no product, no save backup, no launch)
# Native launch: only prometheus runs this with -LaunchGame via run_real_play_probe.ps1.
[CmdletBinding()]
param(
    [string]$ProductPath,
    [string]$Out,
    [ValidateSet('Motion', 'Performance')][string]$Measurement = 'Motion',
    [ValidateRange(1, 5)][int]$Repeats = 3,
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$instance = 'boss-presentation-bulletking'
$recordPath = Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$casesPath = Join-Path $PSScriptRoot 'fixtures\boss-presentation\bullet-king\cases.json'
$driverPath = Join-Path $PSScriptRoot 'RealPlayBossPresentationBulletKing.cs'
$analyzerPath = Join-Path $PSScriptRoot 'analyze_boss_presentation_bulletking.py'
$runnerPath = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$probePath = Join-Path $PSScriptRoot 'RealPlayProbe.cs'
$arenaPath = Join-Path $PSScriptRoot 'RealPlayProjectileInstanceArena.cs'
foreach ($path in @($recordPath, $casesPath, $driverPath, $analyzerPath, $runnerPath, $probePath, $arenaPath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing #77 input: $path" }
}
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
$cases = Get-Content -LiteralPath $casesPath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne 77 -or $record.instance -cne $instance) {
    throw 'The #77 instance record is not the admitted boss-presentation-bulletking entry.'
}
if ($record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance) {
    throw 'The #77 entry is not admitted by its instance record.'
}
if ([double]$record.native_entry.fixture_health -ne 100.0) {
    throw 'The Bullet King presentation entry must freeze fixture health at 100 (no 1000, no refill).'
}
if (@($record.native_entry.cases).Count -ne 3) {
    throw 'The #77 entry must publish exactly the intro/toadie/death cases.'
}
if ($Repeats -lt [int]$record.native_entry.repeats_range[0] -or $Repeats -gt [int]$record.native_entry.repeats_range[1]) {
    throw "Repeats must stay inside the record's admitted range."
}
$seconds = if ($Measurement -ceq 'Motion') { [int]$record.native_entry.motion_seconds } else { [int]$record.native_entry.performance_seconds }
if ($seconds -lt 5 -or $seconds -gt 240) { throw 'The admitted observation seconds are outside the runner range.' }

# Offline registration contract: the entry is reachable only through these append-only lines.
function Assert-Contains([string]$text, [string]$needle, [string]$what) {
    if (-not $text.Contains($needle)) { throw "Missing shared registration ($what): $needle" }
}
$probeText = Get-Content -LiteralPath $probePath -Raw
Assert-Contains $probeText 'InstallBossPresentationBulletKingDiagnostics(observation);' 'install'
Assert-Contains $probeText 'if (BossPresentationBulletKingMode) ObserveBossPresentationBulletKingFrame();' 'per-frame'
Assert-Contains $probeText 'else if (BossPresentationBulletKingMode) yield return BossPresentationBulletKingChecks();' 'checks'
$runnerText = Get-Content -LiteralPath $runnerPath -Raw
Assert-Contains $runnerText "'RealPlayBossPresentationBulletKing.cs'" 'source-list'
Assert-Contains $runnerText '(Join-Path $inputs ''RealPlayBossPresentationBulletKing.cs'')' 'csc-list'
if (($runnerText.Split("'boss-presentation-bulletking'").Count - 1) -lt 3) {
    throw 'The runner does not admit boss-presentation-bulletking in its source lists and three instance whitelists.'
}
$arenaText = Get-Content -LiteralPath $arenaPath -Raw
Assert-Contains $arenaText 'BossPresentationBulletKingInstanceId' 'arena-const'
Assert-Contains $arenaText 'new Admission(BossPresentationBulletKingInstanceId, Default)' 'arena-admission'
# Offline item contract: every expected item id in the matrix must exist in the driver's builder.
$driverText = Get-Content -LiteralPath $driverPath -Raw
foreach ($caseName in @('intro', 'toadie', 'death')) {
    $caseEntry = $cases.cases.$caseName
    foreach ($group in @($caseEntry.host_items, $caseEntry.client_items)) {
        foreach ($item in $group) {
            if (-not $driverText.Contains('"' + [string]$item.id + '"')) {
                throw "The driver does not publish the case item '$($item.id)' required by the matrix."
            }
        }
    }
}

$axis = $record.native_entry.argv_axes.$Measurement
if (-not $axis) { throw "The record publishes no $Measurement argv axis." }
$argv = @('-NoProfile', '-File', $runnerPath, '-ProjectileInstance', $instance,
    '-ProjectileInstanceArena', '-ProjectileCount', $Repeats.ToString(), '-ProjectileSeconds', $seconds.ToString(),
    '-ProjectileObservation', $Measurement, '-ProjectileFrameRate', '60', '-RoleCount', '2', '-DifferentCharacters',
    '-ClockSource', 'product', '-CameraView', 'room', '-GraphicsBackend', 'native', '-GraphicsThreading', 'default',
    '-ScreenshotCapture', 'unity', '-TimeoutSeconds', '600')
foreach ($token in @('-ProjectileInstanceArena', '-ProjectileCount', '3', '-ProjectileObservation', 'Motion')) {
    if (-not $axis.Contains($token)) { throw "The $Measurement axis disagrees with the frozen argv shape ($token)." }
}
if ($ValidateOnly) {
    [ordered]@{
        schema = 1; issue = 77; instance = $instance; checks = 'PASS'; measurement = $Measurement; repeats = $Repeats
        seconds = $seconds; instanceCaseSha256 = $recordHash; argv = $argv; fixtureHealth = 100
        launch = 'not_requested'; note = 'offline gate only; no product, save backup, process or launch touched'
    } | ConvertTo-Json -Depth 6
    exit 0
}
if (-not $ProductPath) { throw 'ProductPath is required for a native launch.' }
if (-not $Out) { throw 'Out is required for a native launch.' }
$Out = [IO.Path]::GetFullPath($Out)
$build = [IO.Path]::GetFullPath((Join-Path $project 'build')) + '\'
if (-not $Out.StartsWith($build, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh build child.'
}
$ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Output has a reparse ancestor.'
    }
    $ancestor = $ancestor.Parent
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing game; nothing launched.' }
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
$productHash = (Get-FileHash -LiteralPath $ProductPath).Hash
$manifestPath = Join-Path (Split-Path -LiteralPath $ProductPath -Parent) 'result.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if (-not $manifest.ok -or $manifest.stage -cne 'compiled' -or $manifest.retained.state -cne 'RETAINED' -or
    $manifest.retained.path -ine $ProductPath -or $manifest.retained.sha256 -cne $productHash) {
    throw 'ProductPath must match its successful retained source-bound manifest.'
}
$null = New-Item -ItemType Directory -Path $Out
$nativeRun = Join-Path $Out 'native'
$receipt = [ordered]@{
    schema = 1; issue = 77; instance = $instance; measurement = $Measurement; status = 'INCOMPLETE'
    repeats = $Repeats; seconds = $seconds; instanceCaseSha256 = $recordHash
    casesSha256 = (Get-FileHash -LiteralPath $casesPath).Hash
    driverSha256 = (Get-FileHash -LiteralPath $driverPath).Hash
    wrapperSha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256 = (Get-FileHash -LiteralPath $runnerPath).Hash
    head = (git -C $project rev-parse HEAD)
    productPath = $ProductPath; productSha256 = $productHash
    cameraView = 'room'; roles = @('A', 'B'); argv = $argv
    startedAt = (Get-Date).ToString('o'); nativeRun = $nativeRun
}
$arguments = @($argv) + @('-LaunchGame', '-UserAuthorizedLive', '-SaveProtectionWaived', '-ProductPath', $ProductPath,
    '-OutputDirectory', $nativeRun)
& $pwsh @arguments 2>&1 | Tee-Object -FilePath (Join-Path $Out 'runner.log')
$receipt.childExit = $LASTEXITCODE
if ($LASTEXITCODE -ne 0) { throw "Native runner exited $LASTEXITCODE; inspect runner.log." }
$native = Get-Content -LiteralPath (Join-Path $nativeRun 'result.json') -Raw | ConvertFrom-Json
if ($native.projectileInstanceCaseSha256 -cne $recordHash -or
    (Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash -or
    (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash) { throw 'Frozen input changed.' }
$perPeer = @{}
foreach ($peerName in @('A', 'B')) {
    $evidencePath = Join-Path $nativeRun "$peerName\projectile-instance.json"
    if (-not (Test-Path -LiteralPath $evidencePath)) { throw "Peer $peerName published no projectile-instance.json." }
    $peer = Get-Content -LiteralPath $evidencePath -Raw | ConvertFrom-Json
    $perPeer[$peerName] = $peer
    if ($peer.issue -ne 77 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement) {
        throw "Peer $peerName is not the admitted #77 $Measurement run."
    }
    if (-not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or
        $peer.status -cne 'NATIVE_OBSERVED_REVIEW_REQUIRED') {
        throw "Peer $peerName did not publish a clean NATIVE_OBSERVED_REVIEW_REQUIRED verdict (status=$($peer.status))."
    }
    if ([double]$peer.fixtureHealth -ne 100.0) { throw "Peer $peerName did not use the unique 100-health fixture entry." }
    if (-not $peer.arenaRequested -or -not $peer.arenaIdentityOk -or -not $peer.arenaEntrance) {
        throw "Peer $peerName did not establish the deterministic arena."
    }
    if (-not $peer.collisionAndDamageUnmodified -or -not $peer.nativeEffectsUnmodified) {
        throw "Peer $peerName modified collision/damage or native effects."
    }
    foreach ($name in @('objectExists', 'screenVisible', 'peersSync', 'performance')) {
        $group = $peer.conclusions.$name
        if ($null -eq $group -or -not $group.passed -or @($group.checks).Count -eq 0) {
            throw "Peer $peerName conclusion group '$name' is missing, empty or not passed."
        }
    }
    $rows = @($peer.cases)
    if ($rows.Count -ne ($Repeats * 3)) { throw "Peer $peerName published $($rows.Count) case receipts, expected $($Repeats * 3)." }
    foreach ($caseName in @('intro', 'toadie', 'death')) {
        $caseRows = @($rows | Where-Object case -ceq $caseName)
        if ($caseRows.Count -ne $Repeats) { throw "Peer $peerName published $($caseRows.Count) '$caseName' receipts, expected $Repeats." }
        foreach ($row in $caseRows) {
            if ($row.status -cne 'OBSERVED') { throw "Peer $peerName $caseName repeat $($row.repeat) status=$($row.status)." }
            if ([int]$row.windowFrames -le 0) { throw "Peer $peerName $caseName repeat $($row.repeat) sampled no frames." }
            if (@($row.items).Count -eq 0) { throw "Peer $peerName $caseName repeat $($row.repeat) published no items." }
            if (@($row.items | Where-Object equal -ne $true).Count -ne 0) {
                throw "Peer $peerName $caseName repeat $($row.repeat) has a false item."
            }
            if (@($row.drops).Count -ne 0) { throw "Peer $peerName $caseName repeat $($row.repeat) dropped observations." }
        }
    }
    $allowed = @($record.uncovered | ForEach-Object { [string]$_.slug })
    foreach ($row in $rows) {
        foreach ($slug in @($row.uncovered)) {
            if ($allowed -notcontains [string]$slug) { throw "Peer $peerName published an unregistered uncovered slug '$slug'." }
        }
    }
}
$receipt.status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'
$receipt.inputRestored = $true
$receipt.externalMonitoring = 'not_used'
$receipt.uncovered = @($record.uncovered | ForEach-Object { [string]$_.slug })
$receipt.cases = @()
foreach ($peerName in @('A', 'B')) {
    foreach ($row in @($perPeer[$peerName].cases)) {
        $receipt.cases += [ordered]@{
            case = $row.case; repeat = $row.repeat; role = $peerName; status = $row.status
            windowFrames = $row.windowFrames; itemCount = @($row.items).Count
            itemsEqual = (@($row.items | Where-Object equal -ne $true).Count -eq 0)
            drops = @($row.drops); uncovered = @($row.uncovered)
        }
    }
}
$receipt.finishedAt = (Get-Date).ToString('o')
$receipt | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'case-receipts.json') -Encoding utf8NoBOM
[ordered]@{ schema = 1; issue = 77; status = $receipt.status; measurement = $Measurement; repeats = $Repeats
    instanceCaseSha256 = $recordHash; childExit = $receipt.childExit; nativeRun = $nativeRun } | ConvertTo-Json -Depth 4
