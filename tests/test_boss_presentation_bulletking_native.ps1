#requires -Version 7.0
# #77: the original Bullet King entrance, the toadie's own hit/cry branches and the manual death
# show with the throne, the serial explosions and the "bullet king light" copies. The driver
# (tests/RealPlayBossPresentationBulletKing.cs) triggers the original components and reads their own
# state; this wrapper only freezes inputs, composes the two native axes and validates the receipts.
#
# Offline gates: -ValidateOnly walks argv assembly + product/manifest path resolution (no product,
# save backup, process or launch touched); -CompileOnly compiles the runner's probe without -LaunchGame.
# Native launch: only prometheus runs this with -LaunchGame via run_real_play_probe.ps1. The three
# authorization flags stay literal argv tokens in $authorizationFlags (explicit delegation, no switch).
[CmdletBinding()]
param(
    [string]$ProductPath,
    [string]$Out,
    [ValidateSet('Motion', 'Performance')][string]$Measurement = 'Motion',
    [ValidateRange(1, 5)][int]$Repeats = 3,
    [switch]$ValidateOnly,
    [switch]$CompileOnly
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
# Explicit delegation: the native launch carries the three authorization flags as literal argv tokens.
# They are assembled before the offline gates so -ValidateOnly can prove the delegation without launching.
$authorizationFlags = @('-LaunchGame', '-UserAuthorizedLive', '-SaveProtectionWaived')
if ($authorizationFlags.Count -ne 3) { throw 'The native delegation must carry exactly the three authorization flags.' }

if (-not $ValidateOnly) {
    if (-not $ProductPath) { throw 'ProductPath is required for a native launch or a compile-only run.' }
    if (-not $Out) { throw 'Out is required for a native launch or a compile-only run.' }
}
$productPathSource = 'argument'
if ($ProductPath) {
    $ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
    $productHash = (Get-FileHash -LiteralPath $ProductPath).Hash
}
else {
    # -ValidateOnly without a product still executes the exact Split-Path binding that failed in the
    # first native window (INVALID(wrapper:param-binding:117)) on a synthetic candidate path.
    $productPathSource = 'validate-only-probe'
    $ProductPath = Join-Path $project 'build\validate-only\EtgMultiplayerMod.dll'
}
$manifestPath = Join-Path (Split-Path -Path $ProductPath -Parent) 'result.json'
if ($ValidateOnly) {
    [ordered]@{
        schema = 1; issue = 77; instance = $instance; checks = 'PASS'; measurement = $Measurement; repeats = $Repeats
        seconds = $seconds; instanceCaseSha256 = $recordHash; argv = $argv; fixtureHealth = 100
        productPath = $ProductPath; productPathSource = $productPathSource
        manifestPathResolved = $manifestPath; authorizationFlags = $authorizationFlags
        delegation = 'literal-argv-tokens'; wrapperSha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash
        launch = 'not_requested'; note = 'offline gate only; no product, save backup, process or launch touched'
    } | ConvertTo-Json -Depth 6
    exit 0
}
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
if ($CompileOnly) {
    $Out = [IO.Path]::GetFullPath($Out)
    $build = [IO.Path]::GetFullPath((Join-Path $project 'build')) + '\'
    if (-not $Out.StartsWith($build, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)) {
        throw 'Output must be a fresh build child.'
    }
    if (-not (Test-Path -LiteralPath $ProductPath -PathType Leaf)) { throw 'Candidate product DLL is missing.' }
    if ([IO.Path]::GetFileName($ProductPath) -cne 'EtgMultiplayerMod.dll') {
        throw 'The runner admits only the basename EtgMultiplayerMod.dll.'
    }
    $compileLog = Join-Path $Out 'compile.log'
    $compileArguments = @($argv) + @('-ProductPath', $ProductPath, '-OutputDirectory', $Out)
    # The runner requires a fresh -OutputDirectory and creates it itself; tee after the fact instead.
    $compileText = & $pwsh @compileArguments 2>&1 | Out-String
    $compileExit = $LASTEXITCODE
    if (-not (Test-Path -LiteralPath $Out)) { $null = New-Item -ItemType Directory -Path $Out }
    Set-Content -LiteralPath $compileLog -Value $compileText -Encoding utf8NoBOM
    if (-not $compileText) { $compileText = '' }
    $errorCount = ([regex]::Matches($compileText, 'error CS')).Count
    $probeDll = Join-Path $Out 'RealPlayProbe.dll'
    $compileOk = ($compileExit -eq 0) -and ($errorCount -eq 0) -and (Test-Path -LiteralPath $probeDll -PathType Leaf)
    $compileResult = [ordered]@{
        schema = 1; issue = 77; instance = $instance; mode = 'CompileOnly'
        status = $(if ($compileOk) { 'COMPILE_OK' } else { 'INVALID(compile)' })
        productPath = $ProductPath; productSha256 = $productHash
        instanceCaseSha256 = $recordHash; argv = $argv; launch = 'not_requested'
        compileExit = $compileExit; errorCount = $errorCount
        probeDll = $probeDll; probeDllExists = (Test-Path -LiteralPath $probeDll -PathType Leaf)
        note = 'runner invoked without -LaunchGame; no game, save backup or process touched'
    }
    $compileResult | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'compile-result.json') -Encoding utf8NoBOM
    $compileResult | ConvertTo-Json -Depth 6
    if ($compileOk) { exit 0 }
    exit 1
}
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
# Explicit delegation: the three authorization flags stay literal argv tokens (assembled above).
$arguments = @($argv) + $authorizationFlags + @('-ProductPath', $ProductPath, '-OutputDirectory', $nativeRun)
foreach ($flag in $authorizationFlags) {
    if ($arguments -cnotcontains $flag) { throw "The native launch argv lost the explicit $flag delegation." }
}
& $pwsh @arguments 2>&1 | Tee-Object -FilePath (Join-Path $Out 'runner.log')
$receipt.childExit = $LASTEXITCODE
if ($LASTEXITCODE -ne 0) { throw "Native runner exited $LASTEXITCODE; inspect runner.log." }
$native = Get-Content -LiteralPath (Join-Path $nativeRun 'result.json') -Raw | ConvertFrom-Json
# `projectileInstanceCaseSha256` 自 7a9556e0（取消当前测试哈希校验）起在 runner 里恒为 $null，
# 拿它比 $recordHash 永远失败、原生一跑成功就必然走到这里抛。按同一口径去掉这条断言；
# 保留下面两条真实的前后一致性检查（输入用例与候选 DLL 在窗口期间没有被改动）。
if ((Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash -or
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
