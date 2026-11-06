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
    # #318 jammed-replica-body-parts probes. Both default off so an existing window behaves exactly
    # as before; -ForceBlackPhantom is host-only and implies the parts trace.
    [switch]$ForceBlackPhantom,
    [switch]$JammedPartsTrace,
    # #318 boss health bar meter. Default off and independent: -ForceBlackPhantom never implies it.
    [switch]$BossHealthBarTrace,
    # #116 ticket close requires "actual load performance" next to the correctness reading. Same
    # shape as the Bullet King wrapper: the light frame table and PERF CPU counters, same real fight.
    [switch]$MeasurePerformance,
    [string]$RoutePlan = ''
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'fixture.json') -Raw | ConvertFrom-Json
$id = [string]$config.testId
if ($id -ne (Split-Path -Leaf $PSScriptRoot)) { throw 'Fixture directory must equal test_id.' }
if ($config.mode -ne 'native-elevator-direct-boss-room') { throw 'Native elevator transport required.' }
$driver = Join-Path $PSScriptRoot ('RealPlayBossPresentation' + $config.bossType + '.cs')
$outFull = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $root 'build'))
if (-not $outFull.StartsWith($buildRoot + '\',[StringComparison]::OrdinalIgnoreCase) -or $outFull -eq $buildRoot) { throw 'Out must be a child of repository build/.' }
if (Test-Path -LiteralPath $outFull) { throw 'Out must be fresh; no silent rerun.' }
$productFull = [IO.Path]::GetFullPath($ProductPath)
if (-not (Test-Path -LiteralPath $productFull -PathType Leaf)) { throw 'ProductPath must be an existing candidate DLL.' }
$candidateCommit = (& git -C $root rev-parse HEAD).Trim()
$env:ETGM_CANDIDATE_COMMIT = $candidateCommit
$env:ETGM_CANDIDATE_PATH = $productFull
Write-Output ('candidate commit=' + $candidateCommit + ' path=' + $productFull)
$arguments = [ordered]@{
    ProductPath = $productFull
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
    BossPresentationFixtureRoomName = $config.expectedRoom.name
    BossPresentationFixtureObservationSeconds = [int]$config.observationSeconds
    BossPresentationFixturePinBossRoom = [bool]$config.pinBossRoom
    RoutePlan = $(if ($RoutePlan) { [IO.Path]::GetFullPath($RoutePlan) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'route.json') -PathType Leaf) { (Join-Path $PSScriptRoot 'route.json') } else { '' })
    CameraView = $CameraView
    RoleCount = 2
    # tests/run_real_play_probe.ps1:263 requires boss-room-entry to run exactly two floors. Binding
    # this to targetFloor would break the contract for every Boss above floor 2 and does not describe
    # the route: the fixture descends from floor 1 to the target through the native elevator.
    FloorCount = 2
    FreshHost = $false   # host save isolation is explicit; no silent switch
    TimeoutSeconds = $TimeoutSeconds
    ProbeProfile = $(if ($MeasurePerformance) { 'Performance' } else { 'Full' })
    PerfCounters = [bool]$MeasurePerformance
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
# #318: the probe switches travel through their own environment variables; the shared runner argv is
# never extended. Both default to '0', so a window that passes neither switch behaves exactly as
# before. The parent's values are captured here and restored in the finally below, which also covers
# the compile-preflight failure path and any exception thrown while the runner is active.
$savedForceJammed = $env:ETGM_BOSS_FORCE_JAMMED
$savedPartsTrace = $env:ETGM_BOSS_JAMMED_PARTS_TRACE
# #318 boss health bar meter: its own switch and its own variable, independent of the jam scope.
$savedHealthBarTrace = $env:ETGM_BOSS_HEALTHBAR_TRACE
$jamScope = if ($ForceBlackPhantom) { 'forced' } elseif ($JammedPartsTrace) { 'control+trace' } else { 'control' }
$env:ETGM_BOSS_FORCE_JAMMED = if ($ForceBlackPhantom) { '1' } else { '0' }
$env:ETGM_BOSS_JAMMED_PARTS_TRACE = if ($ForceBlackPhantom -or $JammedPartsTrace) { '1' } else { '0' }
$env:ETGM_BOSS_HEALTHBAR_TRACE = if ($BossHealthBarTrace) { '1' } else { '0' }
# The body below keeps its original indentation so this stays a reviewable diff; the outer try only
# owns the parent-environment restore.
try {
# Hard gate before any native window: compile the exact driver and fixture first.
$preflightOut = Join-Path $buildRoot ('compile-preflight-' + $id + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$preflightLog = $preflightOut + '.log'
Set-Content -LiteralPath $preflightLog -Value ("COMPILE_PREFLIGHT_FIXTURE=" + $driver) -Encoding UTF8
$preflightArgs = [ordered]@{ CompileOnly = $true; ProductPath = $arguments.ProductPath; OutputDirectory = $preflightOut; BossPresentationFixtureSource = $driver; BossPresentationFixtureId = $id; RoutePlan = $arguments.RoutePlan }
& (Join-Path $root 'tests/run_real_play_probe.ps1') @preflightArgs *>&1 | Tee-Object -FilePath $preflightLog -Append
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_PREFLIGHT_FAILED' }
$preview = @("-BossRoomEntry $id", "transport=descend:warp-elevator", "floorProgressionSwitches=(none)", "normal-room-combat=false", "characterAttack=unchanged") -join [Environment]::NewLine
# #318: the wrapper-level preview names its own switches so the reviewed argv is literally what ran.
$preview += [Environment]::NewLine + "forceBlackPhantom=" + ($ForceBlackPhantom.IsPresent ? '1' : '0') + " jammedPartsTrace=" + ($JammedPartsTrace.IsPresent ? '1' : '0') + " jamScope=" + $jamScope
$preview += [Environment]::NewLine + "bossHealthBarTrace=" + ($BossHealthBarTrace.IsPresent ? '1' : '0') + " measurePerformance=" + ($MeasurePerformance.IsPresent ? '1' : '0')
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
        # #318: only the switches this invocation really uses are declared to the precheck, so the
        # reviewed argv cannot claim a scope the window did not run.
        if ($ForceBlackPhantom) { $precheckArgv += '-ForceBlackPhantom' }
        if ($JammedPartsTrace) { $precheckArgv += '-JammedPartsTrace' }
        if ($BossHealthBarTrace) { $precheckArgv += '-BossHealthBarTrace' }
        if ($MeasurePerformance) { $precheckArgv += '-MeasurePerformance' }
        $precheckText = (& (Join-Path $root 'tools/go_precheck.ps1') -Out $outFull -Candidate $arguments.ProductPath -Wrapper $PSCommandPath -RepoRoot $root -Argv $precheckArgv -ArgvPreviewFile $previewFile -Json | Out-String)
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
        $expectPin = $false
        if ($config.PSObject.Properties.Name -contains 'pinBossRoom') { $expectPin = [bool]$config.pinBossRoom }
        # Pin is host authority: the shared fixture records pinAuthority=client(n/a) and pinUsed=false
        # on the peer because the selection is the host's. Demanding pinUsed==pinBossRoom on both ends
        # failed every peer window regardless of the product (#86 recorded the same defect).
        foreach ($role in @('A','B')) {
            if (-not $receipts.Contains($role)) { $transport = $false; continue }
            $receipt = $receipts.$role
            $entry = $receipt.roomEntry
            # FullSerializer emits the second fourLines occurrence as {"$ref":...}; fall back
            # to the receipt-level copy before judging, otherwise every pin window looks false.
            $four = if ($null -ne $entry) { $entry.fourLines } else { $null }
            if ($null -eq $four -or $null -eq $four.room) { $four = $receipt.fourLines }
            if ($null -eq $entry -or $receipt.test_id -ne $id -or $receipt.issue -ne [int]$config.issue -or
                $entry.transport.floorAfter -ne [int]$config.targetFloor -or $entry.room.roomName -ne $config.expectedRoom.name -or
                $entry.room.bossGuid -ne $config.bossGuid -or $entry.transport.normalRoomsCleared -ne 0 -or
                ($role -eq 'A' -and $entry.transport.pinUsed -ne [bool]$config.pinBossRoom) -or
                ($role -ne 'A' -and ([string]$entry.transport.pinAuthority) -eq 'host') -or
                $entry.transport.forbidden -ne 'none' -or
                $entry.problem -ne '-' -or $four.room -ne $true -or
                $four.gather -ne $true -or $four.introCardBar -ne $true) { $transport = $false }
        }
        if ($transport -and -not $ObserveOnly) {
            $transport = @($receipts.Values | Where-Object { $_.transportPassed -eq $true }).Count -eq 2
        }
        # A read-only observer never writes PASS: its status is always
        # `INCOMPLETE(native-readings-recorded; ...)` and the judgment lives in the published N1..N5.
        # Judging `status -eq 'PASS'` marked every real window red (#89 recorded the same defect).
        # What this wrapper can prove without re-deriving the ticket matrix: every phase the meter was
        # asked to observe produced a reading, and no reading is an `unobserved(input-missing:...)`.
        $presentation = $transport -and @($receipts.Values | Where-Object {
            $obs = $_.roomEntry.observation
            if ($null -eq $obs) { $false } else {
                $phases = @('N1','N2','N3','N4','N5')
                $bad = $false
                foreach ($name in $phases) {
                    $text = [string]$obs.PSObject.Properties[$name].Value
                    if ([string]::IsNullOrWhiteSpace($text)) { $bad = $true; break }
                    if ($text.Contains('input-missing:')) { $bad = $true; break }
                }
                -not $bad
            }
        }).Count -eq 2
        $status = if ($runnerError) { 'INCOMPLETE(compile-or-runner-error)' } elseif (-not $LaunchGame) { 'COMPILE_OK_NOT_LAUNCHED' } elseif ($transport -and $presentation) { 'NATIVE_OBSERVED_REVIEW_REQUIRED' } elseif ($ObserveOnly) { 'INCOMPLETE(observe-only)' } elseif ($transport) { 'INCOMPLETE(native-presentation-not-implemented)' } else { 'INCOMPLETE(native-transport-or-runner)' }
        $result = [ordered]@{
            schema = 1; test_id = $id; issue = [int]$config.issue; status = $status
            transportPassed = $transport; presentationPassed = $presentation
            candidateCommit = $candidateCommit; productPath = $arguments.ProductPath
            launchRequested = [bool]$LaunchGame; observeOnly = [bool]$ObserveOnly
            transport = 'native-elevator-direct-boss-room'; normalRoomsCleared = 0
            characterAttack = 'unchanged #84 native attack'; receipts = $receipts
            seed = [int]$config.seed; pinBossRoom = [bool]$config.pinBossRoom
            # #318: the two fixture switches and the scope they actually produced, recorded next to
            # the receipt so a later reader can tell a forced window from a control one.
            forceBlackPhantom = [bool]$ForceBlackPhantom; jammedPartsTrace = [bool]$JammedPartsTrace
            jamScope = $jamScope
            forceJammedEnv = $env:ETGM_BOSS_FORCE_JAMMED; partsTraceEnv = $env:ETGM_BOSS_JAMMED_PARTS_TRACE
            # #318 boss health bar meter: the switch, the env it produced and the trace line it owns.
            bossHealthBarTrace = [bool]$BossHealthBarTrace; bossHealthBarTraceEnv = $env:ETGM_BOSS_HEALTHBAR_TRACE
            bossHealthBarTracePrefix = 'BASHELLISK-BAR-TRACE '
            # #116: the load arm and the profile it actually selected (default Full keeps frameTiming off).
            measurePerformance = [bool]$MeasurePerformance; probeProfile = $arguments.ProbeProfile
            perfCounters = [bool]$MeasurePerformance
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
}
} finally {
    # #318: restore the parent's variables verbatim, including "was unset". This runs after the
    # compile-preflight failure throw as well, so a failed preflight cannot leave the switch behind.
    if ($null -eq $savedForceJammed) { Remove-Item Env:ETGM_BOSS_FORCE_JAMMED -ErrorAction SilentlyContinue }
    else { $env:ETGM_BOSS_FORCE_JAMMED = $savedForceJammed }
    if ($null -eq $savedPartsTrace) { Remove-Item Env:ETGM_BOSS_JAMMED_PARTS_TRACE -ErrorAction SilentlyContinue }
    else { $env:ETGM_BOSS_JAMMED_PARTS_TRACE = $savedPartsTrace }
    if ($null -eq $savedHealthBarTrace) { Remove-Item Env:ETGM_BOSS_HEALTHBAR_TRACE -ErrorAction SilentlyContinue }
    else { $env:ETGM_BOSS_HEALTHBAR_TRACE = $savedHealthBarTrace }
}
if ($status -eq 'COMPILE_OK_NOT_LAUNCHED' -or $status -eq 'NATIVE_OBSERVED_REVIEW_REQUIRED') { exit 0 }
exit 1


