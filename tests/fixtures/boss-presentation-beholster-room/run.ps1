#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(30,1800)][int]$Seconds = 600,
    [ValidateRange(120,2400)][int]$TimeoutSeconds = 1200,
    [ValidateSet('native','room')][string]$CameraView = 'room',
    [switch]$LaunchGame, [switch]$ObserveOnly,
    [ValidateRange(0,2147483647)][int]$Seed = 0,
    [switch]$BossPresentationFixturePinBossRoom,
    [string]$RoutePlan = ''
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'fixture.json') -Raw | ConvertFrom-Json
$id = [string]$config.testId
if ($id -ne (Split-Path -Leaf $PSScriptRoot)) { throw 'Fixture directory must equal test_id.' }
if ($config.mode -ne 'native-elevator-direct-boss-room') { throw 'Native elevator transport required.' }
$driver = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot ('RealPlayBossPresentation' + $config.bossType + '.cs'))).Path
$outFull = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $root 'build'))
if (-not $outFull.StartsWith($buildRoot + '\',[StringComparison]::OrdinalIgnoreCase) -or $outFull -eq $buildRoot) { throw 'Out must be a child of repository build/.' }
if (Test-Path -LiteralPath $outFull) { throw 'Out must be fresh; no silent rerun.' }
$previousObservationSeconds = $env:ETGM_BOSS_OBSERVATION_SECONDS
$env:ETGM_BOSS_OBSERVATION_SECONDS = [string]$config.observationSeconds
$expectedRoomName = if ($null -ne $config.expectedRoom.PSObject.Properties['name'] -and $config.expectedRoom.name) { [string]$config.expectedRoom.name } else { [string]$config.expectedRoom.namePattern }
# Keep registration and the in-game observer on the declared identity. `allowed` restricts
# receipt acceptance; it must not silently replace the identity with a different room name.
# Native82c proved BeholsterRoom01 contains the ordinary Beholster bossGuid, so pin naturally
# selects that admitted room without changing shared room-entry priority.
$expectedRoomPattern = if ($null -ne $config.expectedRoom.PSObject.Properties['namePattern']) { [string]$config.expectedRoom.namePattern } else { '' }
$expectedRoomAllowed = if ($null -ne $config.expectedRoom.PSObject.Properties['allowed']) { @($config.expectedRoom.allowed) -join ',' } else { '' }
function Test-ExpectedBossRoom([string]$Room) {
    if ([string]::IsNullOrWhiteSpace($Room)) { return $false }
    # An explicit allowed list is restrictive, not one more alternative: native82c pinned the
    # first placed-guid room (BeholsterRoom01), which the broad pattern would wrongly accept.
    if ($expectedRoomAllowed) { return (@($expectedRoomAllowed -split ',') -contains $Room) }
    if ($expectedRoomName -and $Room -ceq $expectedRoomName) { return $true }
    if ($expectedRoomPattern -and $Room.StartsWith($expectedRoomPattern, [StringComparison]::Ordinal)) { return $true }
    return $false
}
$arguments = [ordered]@{
    ProductPath = [IO.Path]::GetFullPath($ProductPath)
    OutputDirectory = $outFull
    BossRoomEntry = $id
    ProgressionStartFloor = 1
    BossRoomTargetFloor = [int]$config.targetFloor
    BossRoomBudget = $Seconds
    BossRoomMode = 'native'
    BossPresentationFixtureSource = $driver
    BossPresentationFixtureId = $id
    BossPresentationFixtureIssue = [int]$config.issue
    BossPresentationFixtureBossGuid = $config.bossGuid
    BossPresentationFixtureTargetFloor = [int]$config.targetFloor
    BossPresentationFixtureRoomName = $expectedRoomName
    BossPresentationFixtureRoomAllowed = $expectedRoomAllowed
    BossPresentationFixtureRoomPattern = $expectedRoomPattern
    BossPresentationFixtureObservationSeconds = [int]$config.observationSeconds
    BossPresentationFixturePinBossRoom = [bool]$config.pinBossRoom
    RoutePlan = $(if ($RoutePlan) { [IO.Path]::GetFullPath($RoutePlan) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'route.json') -PathType Leaf) { (Join-Path $PSScriptRoot 'route.json') } else { '' })
    CameraView = $CameraView
    RoleCount = 2
    # Contract: tests/run_real_play_probe.ps1:222 requires boss-room-entry FloorCount exactly 2.
    # Never bind this to targetFloor; floor-1 bosses would fail ValidateRange(2,5).
    FloorCount = 2
    FreshHost = $false   # host save isolation is explicit; no silent switch
    TimeoutSeconds = $TimeoutSeconds
}
if ($Seed -gt 0 -and [int]$config.seed -ne $Seed) { throw 'Seed argument contradicts fixture.json.' }
if ($BossPresentationFixturePinBossRoom -and -not [bool]$config.pinBossRoom) { throw 'Pin switch contradicts fixture.json.' }
if ($null -ne $config.PSObject.Properties['postKillHoldSeconds']) {
    $postKillHold = [int]$config.postKillHoldSeconds
    if ($postKillHold -lt 1 -or $postKillHold -gt 120) { throw 'INVALID(fixture:post-kill-hold-invalid)' }
    $arguments.BossPresentationFixturePostKillHoldSeconds = $postKillHold
}
if ($null -ne $config.PSObject.Properties['seed'] -and [int]$config.seed -gt 0) { $arguments.Seed = [int]$config.seed }
$env:ETGM_BOSS_PRESENTATION_OBSERVE_ONLY = if ($ObserveOnly) { "1" } else { "0" }
$files = @(
    "tests/fixtures/$id/fixture.json",
    "tests/fixtures/$id/route.json",
    "tests/fixtures/$id/RealPlayBossPresentation$($config.bossType).cs",
    "tests/fixtures/$id/issue-registration.md",
    'tests/RealPlayBossPresentationFixture.cs',
    'tests/RealPlayBossRoutePlan.cs',
    'tests/ProbeBossRoutePlan.ps1',
    'tests/RealPlayProbe.cs',
    'tests/run_real_play_probe.ps1'
)
$fileSha = @($files | ForEach-Object { $_ + "=" + (Get-FileHash -LiteralPath (Join-Path $root $_) -Algorithm SHA256).Hash })
# Hard gate after #85: every fixture compiles its exact driver sources before any native window.
$preflightOut = Join-Path $buildRoot ('compile-preflight-' + $id + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$preflightLog = $preflightOut + '.log'
Set-Content -LiteralPath $preflightLog -Value ("COMPILE_PREFLIGHT_FIXTURE=" + $driver) -Encoding UTF8
# Compile-only proves the driver builds; route/seed baseline is a launch gate below and must not
# turn a compile preflight into a false product/native result.
$preflightArgs = [ordered]@{ CompileOnly = $true; ProductPath = $arguments.ProductPath; OutputDirectory = $preflightOut; BossPresentationFixtureSource = $driver; BossPresentationFixtureId = $id; RoutePlan = $arguments.RoutePlan }
& (Join-Path $root 'tests/run_real_play_probe.ps1') @preflightArgs *>&1 | Tee-Object -FilePath $preflightLog -Append
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_PREFLIGHT_FAILED' }
# Launch-time seed gate: compile-only must not treat a known-bad default seed as a product result.
if ($LaunchGame -and $null -ne $config.PSObject.Properties['seedBaseline']) {
    $baselineSeed = [int]$config.seedBaseline.seed
    $baselineRoom = [string]$config.seedBaseline.room
    if ($baselineSeed -gt 0 -and -not (Test-ExpectedBossRoom $baselineRoom)) {
        throw ('INVALID(fixture:seed-baseline-diverged) seed=' + $baselineSeed + ' floor=' + [int]$config.targetFloor + ' expected=' + $expectedRoomName + ' baseline=' + $baselineRoom + ' dungeonSha=' + [string]$config.seedBaseline.dungeonSha)
    }
}

$preview = @("-BossRoomEntry $id", "transport=descend:warp-elevator", "floorProgressionSwitches=(none)", "normal-room-combat=false", "characterAttack=unchanged") -join [Environment]::NewLine
$previewFile = [IO.Path]::GetTempFileName()
$traceFile = [IO.Path]::GetTempFileName()
$runnerError = $null
$precheckText = $null
try {
    [IO.File]::WriteAllText($previewFile, $preview, [Text.UTF8Encoding]::new($false))
    if ($LaunchGame) {
        $arguments.LaunchGame = $true
        $arguments.UserAuthorizedLive = $true
        $arguments.SaveProtectionWaived = $true
        $precheckArgv = @('-ProductPath','-Out','-Seconds','-TimeoutSeconds','-CameraView','-LaunchGame','-ObserveOnly','-RoutePlan')
        if ([int]$config.seed -gt 0) { $precheckArgv += '-Seed' }
        if ([bool]$config.pinBossRoom) { $precheckArgv += '-BossPresentationFixturePinBossRoom' }
        $precheckText = (& (Join-Path $root 'tools/go_precheck.ps1') -RepoRoot $root -Out $outFull -Candidate $arguments.ProductPath -Wrapper $PSCommandPath -FileSha $fileSha -Argv $precheckArgv -ArgvPreviewFile $previewFile -Json | Out-String)
        if ($LASTEXITCODE -ne 0) { throw 'Precheck refused; no native launch.' }
    }
    try { & (Join-Path $root 'tests/run_real_play_probe.ps1') @arguments *>&1 | Tee-Object -FilePath $traceFile } catch { $runnerError = $_.Exception.Message }
} finally {
    if (Test-Path -LiteralPath $outFull -PathType Container) {
        $receipts = [ordered]@{}
        foreach ($role in @('A','B')) {
            $path = Join-Path (Join-Path $outFull $role) 'projectile-instance.json'
            if (Test-Path -LiteralPath $path) { $receipts[$role] = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json }
        }
        $transport = $LaunchGame -and -not $runnerError -and $receipts.Count -eq 2
        $presentation = $false
        if ($receipts.Count -eq 2 -and $receipts.A.roomEntry.room.dungeonSha -ne $receipts.B.roomEntry.room.dungeonSha) { $transport = $false }
        foreach ($role in @('A','B')) {
            if (-not $receipts.Contains($role)) { $transport = $false; continue }
            $receipt = $receipts.$role
            $entry = $receipt.roomEntry
            # FullSerializer may emit the second fourLines as a reference; use the receipt copy.
            $four = if ($null -ne $entry) { $entry.fourLines } else { $null }
            if ($null -eq $four -or $null -eq $four.room) { $four = $receipt.fourLines }
            # seedBaseline is `unset` when pin selects the room by guid (seed=0): it is NOT a claim
            # that a historical seed reproduced this room. `matches` only applies to a declared
            # nonzero seed, which no longer exists after native82b diverged.
            $baselineOk = if ([int]$config.seed -gt 0) { $entry.room.seedBaseline -eq 'matches' }
                else { $entry.room.seedBaseline -eq 'unset' -or $entry.room.seedBaseline -eq '-' }
            if ($null -eq $entry -or $receipt.test_id -ne $id -or $receipt.issue -ne [int]$config.issue -or
                $entry.transport.floorAfter -ne [int]$config.targetFloor -or -not (Test-ExpectedBossRoom $entry.room.roomName) -or
                $entry.room.bossGuid -ne $config.bossGuid -or
                $entry.room.bossGuidSeen -ne [string]$config.expectedBossGuidSeen -or
                $entry.room.bossPlacedCount -ne [int]$config.expectedBossPlacedCount -or
                -not $baselineOk -or
                $entry.transport.normalRoomsCleared -ne 0 -or
                # Pin is host authority: the peer reports pinAuthority=client(n/a), pinUsed=false.
                ($role -eq 'A' -and $entry.transport.pinUsed -ne [bool]$config.pinBossRoom) -or
                ($role -ne 'A' -and ([string]$entry.transport.pinAuthority) -ne 'client(n/a)') -or
                $entry.transport.forbidden -ne 'none' -or
                $entry.problem -ne '-' -or $four.room -ne $true -or
                $four.gather -ne $true -or $four.introCardBar -ne $true) { $transport = $false }
        }
        if ($transport -and -not $ObserveOnly) {
            $transport = @($receipts.Values | Where-Object { $_.transportPassed -eq $true }).Count -eq 2
        }
        # The observer records readings and publishes N1..N5; its status is deliberately
        # INCOMPLETE(native-readings-recorded...), never PASS. Judge field presence instead of
        # demanding a status the read-only observer can never emit (same fix as #85/#89).
        $presentation = $transport -and @($receipts.Values | Where-Object {
            $obs = $_.roomEntry.observation
            if ($null -eq $obs) { $false } else {
                $bad = $false
                foreach ($name in @('N1','N2','N3','N4','N5')) {
                    $text = [string]$obs.PSObject.Properties[$name].Value
                    if ([string]::IsNullOrWhiteSpace($text) -or $text.StartsWith('unobserved(')) { $bad = $true; break }
                }
                -not $bad
            }
        }).Count -eq 2
        $status = if ($runnerError) { 'INCOMPLETE(compile-or-runner-error)' } elseif (-not $LaunchGame) { 'COMPILE_OK_NOT_LAUNCHED' } elseif ($transport -and $presentation) { 'NATIVE_OBSERVED_REVIEW_REQUIRED' } elseif ($ObserveOnly) { 'INCOMPLETE(observe-only)' } elseif ($transport) { 'INCOMPLETE(native-presentation-not-implemented)' } else { 'INCOMPLETE(native-transport-or-runner)' }
        $result = [ordered]@{
            schema = 1; test_id = $id; issue = [int]$config.issue; status = $status
            transportPassed = $transport; presentationPassed = $presentation
            productSha256 = (Get-FileHash -LiteralPath $arguments.ProductPath -Algorithm SHA256).Hash
            roomName = if ($receipts.Contains('A') -and $null -ne $receipts.A.roomEntry) { [string]$receipts.A.roomEntry.room.roomName } else { $null }
            bossGuidSeen = if ($receipts.Contains('A') -and $null -ne $receipts.A.roomEntry) { [string]$receipts.A.roomEntry.room.bossGuidSeen } else { $null }
            bossPlacedCount = if ($receipts.Contains('A') -and $null -ne $receipts.A.roomEntry) { [int]$receipts.A.roomEntry.room.bossPlacedCount } else { 'unobserved(no-receipts)' }
            saveIsolation = 'unobserved(no-explicit-save-dirs)'
            pinUsed = if ($receipts.Count -eq 2 -and $null -ne $receipts.A.roomEntry) { [bool]$receipts.A.roomEntry.transport.pinUsed } else { 'unobserved(no-receipts)' }
            seedBaseline = if ($receipts.Contains('A') -and $null -ne $receipts.A.roomEntry) { [string]$receipts.A.roomEntry.room.seedBaseline } else { 'unobserved(no-receipts)' }
            launchRequested = [bool]$LaunchGame; observeOnly = [bool]$ObserveOnly
            seed = [int]$config.seed; pinBossRoom = [bool]$config.pinBossRoom
            transport = 'native-elevator-direct-boss-room'; normalRoomsCleared = 0
            characterAttack = 'unchanged #84 native attack'; receipts = $receipts
            runnerError = $runnerError; productAcceptance = $false; issueClosureEligible = $false
            precheckStatus = if ($precheckText) { ($precheckText | ConvertFrom-Json).status } else { $null }
            screenshotBoundary = 'fixture screenshots outside owned runtime are not presentation acceptance'
        }
        $json = $result | ConvertTo-Json -Depth 18
        [IO.File]::WriteAllText((Join-Path $outFull ($id + ".json")), $json, [Text.UTF8Encoding]::new($false))
        [IO.File]::WriteAllText((Join-Path $outFull 'wrapper-result.json'), $json, [Text.UTF8Encoding]::new($false))
        if ($precheckText) { [IO.File]::WriteAllText((Join-Path $outFull 'go-precheck.json'), $precheckText, [Text.UTF8Encoding]::new($false)) }
        [IO.File]::WriteAllText((Join-Path $outFull 'argv-preview.txt'), $preview, [Text.UTF8Encoding]::new($false))
        Copy-Item -LiteralPath $traceFile -Destination (Join-Path $outFull ($id + ".trace.log"))
        $result | ConvertTo-Json -Depth 5
    }
    Remove-Item -LiteralPath $previewFile, $traceFile -Force -ErrorAction SilentlyContinue
    if ($null -eq $previousObservationSeconds) { Remove-Item Env:ETGM_BOSS_OBSERVATION_SECONDS -ErrorAction SilentlyContinue }
    else { $env:ETGM_BOSS_OBSERVATION_SECONDS = $previousObservationSeconds }
}
if ($status -eq 'COMPILE_OK_NOT_LAUNCHED' -or $status -eq 'NATIVE_OBSERVED_REVIEW_REQUIRED') { exit 0 }
exit 1


