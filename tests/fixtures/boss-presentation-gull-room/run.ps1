#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(30,1800)][int]$Seconds = 600,
    [ValidateRange(120,2400)][int]$TimeoutSeconds = 1200,
    [ValidateSet('native','room')][string]$CameraView = 'room',
    # Optional explicit route plan; empty means "use this fixture's route.json" so the argv keyset,
    # the real launch and the compile-preflight all stay identical.
    [string]$RoutePlan = '',
    # GO-80f: explicit temporary save directories. This fixture passes only -ClientSaveDirectory, which makes
    # B take the participantSaveDirectory branch (run_real_play_probe.ps1:1134) so useProgression=false for both
    # roles: neither peer copies a real Slot*.save. -HostSaveDirectory is declared for parity and left unused.
    [string]$ClientSaveDirectory = '',
    [string]$HostSaveDirectory = '',
    [switch]$LaunchGame, [switch]$ObserveOnly
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
# Fixture-local transport verdict (shared gates stay untouched). See transport-judgement.ps1.
$transportJudgementPath = Join-Path $PSScriptRoot 'transport-judgement.ps1'
if (-not (Test-Path -LiteralPath $transportJudgementPath -PathType Leaf)) { throw 'transport-judgement.ps1 missing.' }
. $transportJudgementPath
# -HostSaveDirectory is declared for argv parity only; this fixture never forwards it, so a caller that
# supplies it must fail closed instead of silently getting the default behaviour.
if (-not [string]::IsNullOrWhiteSpace($HostSaveDirectory)) { throw 'INVALID(host-save-dir:not-wired)' }
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'fixture.json') -Raw | ConvertFrom-Json
$id = [string]$config.testId
if ($id -ne (Split-Path -Leaf $PSScriptRoot)) { throw 'Fixture directory must equal test_id.' }
if ($config.mode -ne 'native-elevator-direct-boss-room') { throw 'Native elevator transport required.' }
$driver = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot ('RealPlayBossPresentation' + $config.bossType + '.cs'))).Path
$outFull = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $root 'build'))
if (-not $outFull.StartsWith($buildRoot + '\',[StringComparison]::OrdinalIgnoreCase) -or $outFull -eq $buildRoot) { throw 'Out must be a child of repository build/.' }
if (Test-Path -LiteralPath $outFull) { throw 'Out must be fresh; no silent rerun.' }
$arguments = [ordered]@{
    ProductPath = [IO.Path]::GetFullPath($ProductPath)
    OutputDirectory = $outFull
    BossRoomEntry = $id
    ProgressionStartFloor = 1
    BossRoomTargetFloor = [int]$config.targetFloor
    BossRoomBudget = $Seconds
    # Pinned seed: with FreshHost the unlock state is fixed, so the same seed reproduces the same room variant.
    Seed = $(if ($null -ne $config.PSObject.Properties['seed']) { [int]$config.seed } else { 0 })
    BossRoomMode = 'native'
    BossPresentationFixtureSource = $driver
    BossPresentationFixtureId = $id
    BossPresentationFixtureIssue = [int]$config.issue
    BossPresentationFixtureBossGuid = $config.bossGuid
    BossPresentationFixtureTargetFloor = [int]$config.targetFloor
    BossPresentationFixtureRoomName = $config.expectedRoom.name
    BossPresentationFixtureRoomAllowed = $(
        if ($null -ne $config.expectedRoom.PSObject.Properties['allowed']) { (@($config.expectedRoom.allowed) -join ',') } else { '' })
    # namePattern is deliberately not forwarded: a free prefix would accept Room06..99 (#80 review).
    BossPresentationFixtureRoomPattern = ''
    BossPresentationFixtureObservationSeconds = [int]$config.observationSeconds
    RoutePlan = $(if (-not [string]::IsNullOrWhiteSpace($RoutePlan)) { [IO.Path]::GetFullPath($RoutePlan) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'route.json') -PathType Leaf) { (Join-Path $PSScriptRoot 'route.json') } else { '' })
    CameraView = $CameraView
    RoleCount = 2
    # GO-80f: FreshHost alone would move "use the progression save" from A to B, and this fixture runs with
    # SaveProtectionWaived=true, so a B-side save could reach the real profile. It is therefore paired with
    # -ClientSaveDirectory (see $arguments below): B takes the participantSaveDirectory branch, useProgression
    # becomes false for both roles, and neither peer copies a real Slot*.save.
    FreshHost = $true
    # Contract: tests/run_real_play_probe.ps1:222 requires boss-room-entry FloorCount exactly 2.
    # Never bind this to targetFloor; floor-1 bosses would fail ValidateRange(2,5).
    FloorCount = 2
    TimeoutSeconds = $TimeoutSeconds
}
# Only bind the key when the caller supplied a temporary client save directory; an empty value keeps the
# historical argv (no key at all) instead of passing an empty string.
if (-not [string]::IsNullOrWhiteSpace($ClientSaveDirectory)) {
    $arguments.ClientSaveDirectory = [IO.Path]::GetFullPath($ClientSaveDirectory)
}
# #80: the native GatlingGull outro only begins inside BossKillCam.EndSequence, i.e. after the kill cam
# itself. The shared 4 s default tore the room down first, so no window could ever see the 100 crows.
if ($null -ne $config.PSObject.Properties['postKillHoldSeconds']) {
    $postKillHold = [int]$config.postKillHoldSeconds
    if ($postKillHold -lt 1 -or $postKillHold -gt 120) { throw 'INVALID(fixture:post-kill-hold-invalid)' }
    $arguments.BossPresentationFixturePostKillHoldSeconds = $postKillHold
}
$env:ETGM_BOSS_PRESENTATION_OBSERVE_ONLY = if ($ObserveOnly) { "1" } else { "0" }
$files = @(
    "tests/fixtures/$id/fixture.json",
    "tests/fixtures/$id/route.json",
    "tests/fixtures/$id/RealPlayBossPresentation$($config.bossType).cs",
    "tests/fixtures/$id/transport-judgement.ps1",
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
$preflightArgs = [ordered]@{ CompileOnly = $true; ProductPath = $arguments.ProductPath; OutputDirectory = $preflightOut; BossPresentationFixtureSource = $driver; BossPresentationFixtureId = $id; RoutePlan = $arguments.RoutePlan }
& (Join-Path $root 'tests/run_real_play_probe.ps1') @preflightArgs *>&1 | Tee-Object -FilePath $preflightLog -Append
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_PREFLIGHT_FAILED' }
$preview = @("-BossRoomEntry $id", "transport=descend:warp-elevator", "floorProgressionSwitches=(none)", "normal-room-combat=false", "characterAttack=unchanged", "SaveProtectionWaived=true (fixture policy, ammoconda-aligned)") -join [Environment]::NewLine
$previewFile = [IO.Path]::GetTempFileName()
$traceFile = [IO.Path]::GetTempFileName()
$runnerError = $null
$precheckText = $null
try {
    [IO.File]::WriteAllText($previewFile, $preview, [Text.UTF8Encoding]::new($false))
    if ($LaunchGame) {
        $arguments.LaunchGame = $true
        $arguments.UserAuthorizedLive = $true
        # saveAdvance is audit metadata only (route.json stays false and is asserted by static-gate);
        # the runner's fail-closed launch assertion requires the waiver to be explicitly true, exactly like
        # the working ammoconda wrapper. Tying it to saveAdvance is what silently blocked this launch path.
        $arguments.SaveProtectionWaived = $true
        # -Argv declares the wrapper's own parameters (go_precheck parses param() and rejects unknown names);
        # -RoutePlan is a real (optional) parameter now, so the argv keyset, the real launch and this preflight agree.
        # -RepoRoot keeps the -FileSha repo-relative paths resolvable even when the wrapper is started from another cwd.
        $precheckText = (& (Join-Path $root 'tools/go_precheck.ps1') -Out $outFull -Candidate $arguments.ProductPath -Wrapper $PSCommandPath -RepoRoot $root -FileSha $fileSha -Argv @('-ProductPath','-Out','-Seconds','-TimeoutSeconds','-CameraView','-RoutePlan','-ClientSaveDirectory','-LaunchGame','-ObserveOnly') -ArgvPreviewFile $previewFile -Json | Out-String)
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
        $runnerResult = $null
        $runnerResultPath = Join-Path $outFull 'result.json'
        if (Test-Path -LiteralPath $runnerResultPath -PathType Leaf) {
            try { $runnerResult = Get-Content -LiteralPath $runnerResultPath -Raw | ConvertFrom-Json } catch { $runnerResult = $null }
        }
        $transport = $LaunchGame -and -not $runnerError -and $receipts.Count -eq 2
        $presentation = $false
        $transportVerdict = [ordered]@{ descendNeeded = $false; reason = 'no-receipts'; entryFloor = 1; targetFloor = [int]$config.targetFloor; peers = [ordered]@{} }
        if ($receipts.Count -eq 2 -and $receipts.A.roomEntry.room.dungeonSha -ne $receipts.B.roomEntry.room.dungeonSha) { $transport = $false }
        foreach ($role in @($receipts.Keys)) {
            $receipt = $receipts[$role]
            $entry = $receipt.roomEntry
            $verdict = Get-GullTransportVerdict -Receipt $receipt -TargetFloor ([int]$config.targetFloor) -EntryFloor 1 -ExpectedRoom ([string]$config.expectedRoom.name)
            $transportVerdict.peers[$role] = $verdict
            $transportVerdict.descendNeeded = [bool]$verdict.descendNeeded
            $transportVerdict.reason = [string]$verdict.reason
            # FullSerializer emits the second occurrence of the same dictionary as {"$ref":"1"}, so
            # entry.fourLines cannot be dereferenced by a plain property read. Fall back to the
            # receipt-level copy exactly like the ammoconda/gorgun wrappers: without this every
            # window is judged INCOMPLETE(native-transport-or-runner) regardless of the real run.
            $four = if ($null -ne $entry) { $entry.fourLines } else { $null }
            if ($null -eq $four -or $null -eq $four.room) { $four = $receipt.fourLines }
            if ($null -eq $entry -or $receipt.test_id -ne $id -or $receipt.issue -ne [int]$config.issue -or
                -not $verdict.passed -or
                $entry.room.bossGuid -ne $config.bossGuid -or $entry.transport.normalRoomsCleared -ne 0 -or
                $entry.transport.pinUsed -ne $false -or $entry.transport.forbidden -ne 'none' -or
                $entry.problem -ne '-' -or $four.room -ne $true -or
                $four.gather -ne $true -or $four.introCardBar -ne $true) { $transport = $false }
        }
        if ($transport -and -not $ObserveOnly) {
            $transport = @($receipts.Values | Where-Object { $_.transportPassed -eq $true }).Count -eq 2
        }
# #80: presentation is derived from the observed fields, never from observation.status (the sample-only
# observer never writes PASS).  A field row counts as measured unless it is an explicit phase/gauge gap.
function Test-GullFieldObserved($receipt) {
    # A real receipt nests the observation under roomEntry and carries no observedSeconds property at
    # all - the sample window is only rendered into that block's `notes` text. The old read was
    # $receipt.observation.observedSeconds, which resolved to nothing on every real window, so this
    # returned $false regardless of the run (g38 had all five rows measured on both peers and still
    # reported presentationPassed=False). Synthetic receipts still pass the observation block directly.
    if ($null -eq $receipt) { return $false }
    $block = $null
    if ($null -ne $receipt.PSObject.Properties['roomEntry'] -and $null -ne $receipt.roomEntry) {
        $block = $receipt.roomEntry.observation
    } elseif ($null -ne $receipt.PSObject.Properties['observation']) {
        $block = $receipt.observation
    }
    if ($null -eq $block) { return $false }
    $seconds = 0
    if ($null -ne $block.PSObject.Properties['observedSeconds']) {
        [void][int]::TryParse([string]$block.observedSeconds, [ref]$seconds)
    }
    if ($seconds -le 0) {
        $notes = [string]$block.notes
        $m = [regex]::Match($notes, 'observedSeconds=(\d+)')
        if ($m.Success) { [void][int]::TryParse($m.Groups[1].Value, [ref]$seconds) }
    }
    if ($seconds -le 0) { return $false }
    foreach ($name in @('N1', 'N2', 'N3', 'N4', 'N5')) {
        $text = [string]$block.PSObject.Properties[$name].Value
        if ([string]::IsNullOrWhiteSpace($text)) { return $false }
        if ($text.StartsWith('unobserved(phase-absent:') -or $text.StartsWith('unobserved(gauge-missing:')) { return $false }
        # #80: 读不到影子 renderer 是「未观测」，不是「影子关着」。它能出现在行中间，所以按子串判；
        # 否则一个整窗都没读到影子的收据照样能判 presentation 通过。
        if ($text.Contains('unobserved(shadow-missing:')) { return $false }
        # #316: 收据层也要拒两种「假实测」——封闭枚举域外值，以及不可达档（表不可达却被写成实测行）。
        if ($text.Contains('replicaTableFields=INVALID(')) { return $false }
        if ($text.Contains('gaugeTarget=MISSING')) { return $false }
    }
    return $true
}
# #316/minos：身高口径必须两端同源 —— 两端都用 sprite bounds（标签 <member>.GetBounds）。
# 任一端出现非 GetBounds 来源（如 doer 成员字段）⇒ unobserved(gauge-method-mismatch:introHeight)，不得判 mismatch；
# 任一端读不到 ⇒ incomplete。本判定**不进** $presentation：height 只作读数，直到一次真窗两端都有同源读数。
function Get-GullHeightSourceText($receipt) {
    if ($null -eq $receipt) { return '' }
    # 与 Test-GullFieldObserved 同一坑：真收据的观测块在 roomEntry.observation 下，没有顶层
    # observation，所以旧写法在每一次真窗上都读到空 ⇒ verdict 恒为 incomplete（g39/g40 即如此）。
    # 合成收据仍直接给 observation 块，两条形状都接受。
    $block = $null
    if ($null -ne $receipt.PSObject.Properties['roomEntry'] -and $null -ne $receipt.roomEntry) {
        $block = $receipt.roomEntry.observation
    } elseif ($null -ne $receipt.PSObject.Properties['observation']) {
        $block = $receipt.observation
    }
    if ($null -eq $block) { return '' }
    $n1 = [string]$block.N1
    $m = [regex]::Match($n1, 'heightSource=([^\s]+)')
    if (-not $m.Success) { return '' }
    return $m.Groups[1].Value
}
function Test-GullHeightSourceSymmetric($receiptA, $receiptB) {
    $a = Get-GullHeightSourceText $receiptA
    $b = Get-GullHeightSourceText $receiptB
    $missing = 'MISSING(introHeight)'
    if ([string]::IsNullOrEmpty($a) -or [string]::IsNullOrEmpty($b) -or $a -eq $missing -or $b -eq $missing) { return 'incomplete' }
    if (-not $a.EndsWith('.GetBounds') -or -not $b.EndsWith('.GetBounds')) { return 'unobserved(gauge-method-mismatch:introHeight)' }
    return 'same-source'
}
        $presentation = $transport -and @($receipts.Values | Where-Object { Test-GullFieldObserved $_ }).Count -eq 2
        $status = if ($runnerError) { 'INCOMPLETE(compile-or-runner-error)' } elseif (-not $LaunchGame) { 'COMPILE_OK_NOT_LAUNCHED' } elseif ($transport -and $presentation) { 'NATIVE_OBSERVED_REVIEW_REQUIRED' } elseif ($ObserveOnly) { 'INCOMPLETE(observe-only)' } elseif ($transport) { 'INCOMPLETE(native-presentation-not-implemented)' } else { 'INCOMPLETE(native-transport-or-runner)' }
        $result = [ordered]@{
            schema = 1; test_id = $id; issue = [int]$config.issue; status = $status
            transportPassed = $transport; presentationPassed = $presentation
            productSha256 = (Get-FileHash -LiteralPath $arguments.ProductPath -Algorithm SHA256).Hash
            launchRequested = [bool]$LaunchGame; observeOnly = [bool]$ObserveOnly
            transport = 'native-elevator-direct-boss-room'; normalRoomsCleared = 0
            transportVerdict = $transportVerdict
            # #316：两端身高口径读数 + 对称判定（只作读数，不参与 presentation）。
            heightSource = [ordered]@{
                A = (Get-GullHeightSourceText $receipts.A)
                B = (Get-GullHeightSourceText $receipts.B)
                verdict = (Test-GullHeightSourceSymmetric $receipts.A $receipts.B)
            }
            saveProtectionWaivedPolicy = 'true (fixture policy, ammoconda-aligned)'
            freshHost = if ($null -ne $runnerResult) { $runnerResult.freshHost } else { $null }
            freshClient = if ($null -ne $runnerResult) { $runnerResult.freshClient } else { $null }
            # run_real_play_probe.ps1:1134 is not echoed by the runner, so this receipt carries a derived copy.
            useProgression = [ordered]@{ basis = 'derived; see run_real_play_probe.ps1:1134'; freshHostRequested = $true;
                clientSaveDirectoryBound = (-not [string]::IsNullOrWhiteSpace($ClientSaveDirectory));
                roleA = $false; roleB = (-not (-not [string]::IsNullOrWhiteSpace($ClientSaveDirectory))) }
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
}
if ($status -eq 'COMPILE_OK_NOT_LAUNCHED' -or $status -eq 'NATIVE_OBSERVED_REVIEW_REQUIRED') { exit 0 }
exit 1


