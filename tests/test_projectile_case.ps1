#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Case,
    [ValidateSet('Offline','Native')][string]$Mode = 'Offline',
    [string]$Out,
    [string]$ProductPath,
    [ValidateRange(1,2048)][int]$Count = 48,
    [ValidateRange(5,90)][int]$Seconds = 15,
    [ValidateSet('Motion','Performance','Allocation')][string]$Measurement = 'Motion',
    [ValidateSet('default','single')][string]$GraphicsThreading = 'default',
    [ValidateSet('legacy','script-overlap')][string]$WaveMode = 'legacy',
    # g190 (#25) and g193 (#23): explicit request for the existing deterministic native fixture
    # arena (T00ARENA33) instead of the naturally generated start room. Off by default, Native-only,
    # and admitted for the two case entries whose own measurement needs a peer-identical room (the
    # enemy-ring load and the teammate-straight player-gun case); the requested and the really used
    # venue are published separately in the receipt, and an arena request that the product did not
    # really establish fails.
    [switch]$FixtureArena,
    # #248-b1（addendum A2）：-FrameTiming 全表帧表请求，Native-only；wrapper 只透传并做收据门，
    # 请求了但任一端 frame-times.tsv 无数据行 ⇒ 该 run 无效（FAIL_FRAME_TIMING），不把 header-only 当成功。
    [switch]$FrameTiming,
    # g166/g167 fixed integration interface: the packet observer's own bound, forwarded to the
    # native runner and on to the game argv. Default 8192 and the 16..65536 range are the
    # agreed contract; this wrapper only forwards the request.
    [ValidateRange(16,65536)][int]$PacketObservationCapacity = 8192,
    [switch]$List
)
$ErrorActionPreference = 'Stop'
# g166: the overlap schedule is a real two-peer native load, so it is observed on the same
# measurement paths as the rest of the native case -- including the default-thread Performance
# run.  g164 wrongly refused Performance here; the only remaining overlap admission is that it
# is Native-only, because there is no offline substitute for a native script-tick load.  The
# request/actual mode and the defaultPerformanceEligible=false boundary on the receipt are
# unchanged, so an overlap run is still not published as a performance acceptance.
if ($WaveMode -ne 'legacy' -and $Mode -eq 'Offline') {
    throw 'WaveMode script-overlap is a Native-only load; there is no offline substitute.'
}
# Single-variable graphics-threading diagnostic admission. The default path is unchanged; a
# non-default request is only a bounded Native single-threaded diagnostic and must be rejected
# before any output directory or save backup is created.
if ($GraphicsThreading -ne 'default') {
    if ($Mode -ne 'Native') { throw 'GraphicsThreading single is a Native-only diagnostic, not an offline substitute.' }
    if ($Measurement -ne 'Motion' -and $Measurement -ne 'Allocation') {
        throw 'GraphicsThreading single is admitted only for Motion or Allocation observation, never Performance.'
    }
}
# g190: the deterministic fixture arena is a native room the game itself generates, so it is only a
# Native request; an offline run has no arena to measure in and must not silently drop the option.
if ($FixtureArena -and $Mode -ne 'Native') {
    throw 'FixtureArena is a Native-only request; there is no offline substitute for the native arena.'
}
# #248-b1：帧表是产品内 -etgm-frame-times 捕获，离线没有替代物；非 Native 请求必须拒绝。
if ($FrameTiming -and $Mode -ne 'Native') {
    throw 'FrameTiming is a Native-only request; there is no offline substitute for the native frame table.'
}
$project = Split-Path $PSScriptRoot -Parent
$catalogPath = Join-Path $PSScriptRoot 'projectile-cases.json'
$catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json
if ($catalog.schema -ne 1 -or @($catalog.cases.id | Select-Object -Unique).Count -ne $catalog.cases.Count) {
    throw 'Invalid projectile case catalog.'
}
if ($List) { $catalog.cases | Format-Table id,issue,offlineCase,native -AutoSize; return }
$selected = @($catalog.cases | Where-Object id -CEQ $Case)
if ($selected.Count -ne 1) { throw 'Select exactly one known case with -Case; use -List.' }
$selected = $selected[0]
# g190/g193: only the two case entries that really measure in the deterministic fixture arena are
# admitted: the #25 heavy-pressure ring and the #23 teammate-straight player-gun case. The ids are
# the same literals the fixture plan binds (ProjectileInstanceArenaPlan.TeammateStraightCaseId and
# .HeavyPressureCaseId) and the same ones the runner gate checks, so no other case, and no unknown
# case, can request it.
if ($FixtureArena -and $selected.id -cnotin @('enemy-ring','teammate-straight')) {
    throw 'FixtureArena is admitted only for the enemy-ring and teammate-straight projectile cases.'
}
if (-not $Out) { throw 'A fresh build child is required with -Out.' }
$Out = [IO.Path]::GetFullPath($Out)
$build = [IO.Path]::GetFullPath((Join-Path $project 'build')) + '\'
if (-not $Out.StartsWith($build, [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $Out)) { throw 'Output must be a fresh build child.' }
$ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Output has a reparse ancestor.'
    }
    $ancestor = $ancestor.Parent
}
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
if (-not (Test-Path -LiteralPath $pwsh -PathType Leaf)) { throw 'Verified PowerShell 7 is unavailable.' }
$receipt = [ordered]@{
    schema=1; case=$Case; issue=$selected.issue; mode=$Mode; status='INCOMPLETE'
    catalogSha256=(Get-FileHash -LiteralPath $catalogPath).Hash
    runnerSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    head=(git -C $project rev-parse HEAD); startedAt=(Get-Date).ToString('o')
    requestedGraphicsThreading=$GraphicsThreading
    requestedWaveMode=$WaveMode
    requestedPacketObservationCapacity=$PacketObservationCapacity
    # g190: the venue request and the venue the product really reported are separate fields; the
    # read-back below fills actualArena from the peers' own case evidence, never from this request.
    requestedFixtureArena=[bool]$FixtureArena
    frameTiming=[bool]$FrameTiming
    actualArena=$null
    arenaEvidenceByRole=$null
    actualWaveMode=$null
    defaultPerformanceEligible=$false
    nativeIsolationVerified=$false; issueClosureEligible=$false
}
if ($Mode -eq 'Offline') {
    if (-not $selected.offlineCase) { throw 'This case requires native geometry evidence; no position-only substitute.' }
    try {
        & $pwsh -NoProfile -File (Join-Path $PSScriptRoot 'test_projectile_motion.ps1') -Out $Out -Case $selected.offlineCase
        $receipt.childExit = $LASTEXITCODE
        $result = Get-Content -LiteralPath (Join-Path $Out 'result.json') -Raw | ConvertFrom-Json
        $receipt.status = $result.status
        $receipt.checks = $result.checks
        if ($LASTEXITCODE -ne 0 -or $result.status -cne 'PASS_OFFLINE' -or $result.checks -ne 1) {
            throw 'The selected independent motion case did not pass.'
        }
    } finally {
        if (Test-Path -LiteralPath $Out) {
            $childResultPath = Join-Path $Out 'result.json'
            $receipt.cleanup = [ordered]@{status='UNVERIFIED';reason='Child cleanup receipt is missing; no retry attempted.'}
            try {
                if (Test-Path -LiteralPath $childResultPath -PathType Leaf) {
                    $childResult = Get-Content -LiteralPath $childResultPath -Raw | ConvertFrom-Json
                    # The child owns cleanup. A blocked attempt must not be retried by this wrapper.
                    if ($null -ne $childResult.cleanup) { $receipt.cleanup = $childResult.cleanup }
                }
            } catch {
                $receipt.cleanup.reason = 'Child cleanup receipt could not be read; no retry attempted.'
                $receipt.cleanup.error = $_.Exception.Message
            }
            $receipt.completedAt = (Get-Date).ToString('o')
            $receipt | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
        }
    }
} else {
    if (-not $selected.native -or -not $ProductPath) { throw 'Native case and source-bound ProductPath required.' }
    if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing game; nothing launched.' }
    $ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
    $receipt.productPath = $ProductPath
    $receipt.productSha256 = (Get-FileHash -LiteralPath $ProductPath).Hash
    $manifestPath = Join-Path (Split-Path $ProductPath -Parent) 'result.json'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if (-not $manifest.ok -or $manifest.stage -cne 'compiled' -or
        $manifest.retained.state -cne 'RETAINED' -or $manifest.retained.path -ine $ProductPath -or
        $manifest.retained.sha256 -cne $receipt.productSha256) {
        throw 'ProductPath must match a successful source-bound private build manifest.'
    }
    $receipt.productManifest = @{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash
        sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
    $receipt.measurement = $Measurement
    $receipt.count = $Count
    $receipt.seconds = $Seconds
    $receipt.nativeDiagnostic = ($GraphicsThreading -ne 'default')
    $receipt.diagnosticScope = if ($GraphicsThreading -ne 'default') {
        'single-variable-graphics-threading-observation; not a default-performance acceptance label'
    } else { 'default-graphics-threading-observation' }
    $null = New-Item -ItemType Directory -Path $Out
    . (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
    . (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
    $formal = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
    $backup = Join-Path $Out 'formal-save-backup'
    $null = New-Item -ItemType Directory -Path $backup
    $before = @(Get-ProbeSaveSnapshot -Directory $formal)
    Copy-ProbeFullSaveBackup -Directory $formal -Before $before -Destination $backup
    $before | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'save-before.json') -Encoding utf8NoBOM
    $native = Join-Path $Out 'native'
    try {
        $arguments = @('-NoProfile','-File',(Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),
            '-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived','-ProductPath',$ProductPath,
            '-ProjectileCase',$Case,'-ProjectileCount',$Count,'-ProjectileSeconds',$Seconds,
            '-ProjectileFrameRate',60,'-OutputDirectory',$native,'-RoleCount',2,'-DifferentCharacters',
            '-ClockSource','product','-CameraView','native','-GraphicsBackend','native',
            '-GraphicsThreading',$GraphicsThreading,'-ProjectileWaveMode',$WaveMode,
            '-PacketObservationCapacity',$PacketObservationCapacity,
            '-ScreenshotCapture','unity','-TimeoutSeconds',300)
        if ($Measurement -eq 'Motion') { $arguments += '-ProjectileMotionTrace' }
        if ($Measurement -eq 'Allocation') { $arguments += '-ProjectileAllocationTrace' }
        # #248-b1（addendum A2）：M1/M2/M3 三臂全开；runner 已有该 switch（run_real_play_probe.ps1:43）。
        if ($FrameTiming) { $arguments += '-FrameTiming' }
        # g190/g193: the arena request is forwarded as its own runner switch, which the runner admits
        # for the two arena case entries alone before it creates any output; the runner turns it into
        # the product's -etgm-projectile-arena argument. With the switch off, the runner is invoked
        # with exactly the arguments this wrapper passed before.
        if ($FixtureArena) { $arguments += '-ProjectileCaseArena' }
        & $pwsh @arguments 2>&1 | Tee-Object -FilePath (Join-Path $Out 'runner.log')
        $receipt.childExit = $LASTEXITCODE
        $receipt.status = if ($LASTEXITCODE -eq 0) { 'NATIVE_OBSERVED_REVIEW_REQUIRED' } else { 'FAIL_NATIVE' }
        # The mode that really ran is read back from the product's own evidence, not restated
        # from the request: a run that silently fell back to legacy must not be published as
        # an overlap observation.
        $evidence = @(Get-ChildItem -LiteralPath $native -Filter 'projectile-case.json' -Recurse -File)
        if ($evidence.Count -eq 2) {
            $modes = @($evidence | ForEach-Object { (Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json).waveMode } |
                Sort-Object -Unique)
            if ($modes.Count -eq 1) { $receipt.actualWaveMode = $modes[0] }
            else { $receipt.actualWaveMode = 'MIXED:' + ($modes -join '|') }
            # g190: the venue each peer really measured in, read back from that peer's own evidence.
            # requested/validated/identity/roomName are the product's own fields, so a run that
            # measured somewhere else cannot be published as an arena run (and vice versa), and an
            # arena request that never became an established fixture arena fails instead of passing
            # as a natural-room observation.
            $arenaRecords = @($evidence | ForEach-Object {
                $record = Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json
                [ordered]@{ peer=(Split-Path (Split-Path $_.FullName -Parent) -Leaf)
                    requested=[bool]$record.arenaRequested; validated=[bool]$record.arenaValidated
                    identity=$record.arenaIdentity; problem=$record.arenaProblem; roomName=$record.roomName
                    roomIndex=$record.arenaRoomIndex; prototypeIndex=$record.arenaPrototypeIndex } })
            $receipt.arenaEvidenceByRole = $arenaRecords
            $identities = @($arenaRecords | ForEach-Object { $_.identity } | Sort-Object -Unique)
            $rooms = @($arenaRecords | ForEach-Object { $_.roomName } | Sort-Object -Unique)
            $receipt.actualArena = if (@($arenaRecords | Where-Object { $_.requested }).Count -eq 0) {
                'natural:' + ($rooms -join '|') }
                elseif (@($arenaRecords | Where-Object { -not $_.validated }).Count -eq 0 -and
                    $identities.Count -eq 1 -and $identities[0]) { 'fixture:' + $identities[0] }
                else { 'MIXED' }
            if ($receipt.childExit -eq 0) {
                if (@($arenaRecords | Where-Object { $_.requested -ne [bool]$FixtureArena }).Count -ne 0) {
                    $receipt.status = 'FAIL_ARENA_VENUE'
                    throw ('The product evidence does not match the requested venue: requestedFixtureArena=' +
                        [bool]$FixtureArena + ' evidence=' + ($arenaRecords | ConvertTo-Json -Compress))
                }
                if ($FixtureArena -and (@($arenaRecords | Where-Object { -not $_.validated }).Count -ne 0 -or
                    $identities.Count -ne 1 -or -not $identities[0])) {
                    $receipt.status = 'FAIL_ARENA_VENUE'
                    throw ('The requested fixture arena was not established on both peers: ' +
                        ($arenaRecords | ConvertTo-Json -Compress))
                }
            }
        } elseif ($FixtureArena -and $receipt.childExit -eq 0) {
            $receipt.status = 'FAIL_ARENA_VENUE'
            throw 'The requested fixture arena has no case evidence to verify it against.'
        }
        # #248-b1（addendum A2）：请求 -FrameTiming 但任一端 frame-times.tsv 无数据行 ⇒ 该 run 无效。
        # header-only 只说明全表没写出来，不能当 PARTIAL/UNCOVERED 成功；这里只做收据门，不改产品侧语义。
        if ($FrameTiming) {
            $frameTimingEvidence = @()
            $emptyFrameTimingEnds = 0
            foreach ($frameRole in @('A', 'B')) {
                $framePath = Join-Path (Join-Path $native $frameRole) 'frame-times.tsv'
                $dataRows = 0
                if (Test-Path -LiteralPath $framePath) {
                    $lineCount = @([IO.File]::ReadAllLines($framePath)).Count
                    if ($lineCount -gt 1) { $dataRows = $lineCount - 1 }
                }
                $frameTimingEvidence += [ordered]@{ role = $frameRole; path = $framePath; dataRows = $dataRows }
                if ($dataRows -eq 0) { $emptyFrameTimingEnds++ }
            }
            $receipt.frameTimingEvidence = $frameTimingEvidence
            $receipt.frameTimingEmptyEnds = $emptyFrameTimingEnds
            if ($emptyFrameTimingEnds -gt 0) {
                if ($receipt.childExit -eq 0) {
                    $receipt.status = 'FAIL_FRAME_TIMING'
                    throw 'FrameTiming was requested but at least one end has no frame-times.tsv data rows; this run is invalid.'
                }
                $receipt.frameTimingVerdict = 'FAIL_FRAME_TIMING (native child already failed; no valid frame table)'
            } else {
                $receipt.frameTimingVerdict = 'FRAME_TIMING_PRESENT'
            }
        }
    } finally {
        $audit = Get-ProbeSaveAudit -Directory $formal -Before $before
        $audit | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'save-after-audit.json') -Encoding utf8NoBOM
        $receipt.backup = $backup
        $receipt.backupBytes = [long]((Get-ChildItem -LiteralPath $backup -Recurse -File | Measure-Object Length -Sum).Sum)
        $receipt.saveAudit = $audit
        $receipt.nativeRun = $native
        $receipt.saveChangesAuthorized = $true
        $receipt.remainingGamePids = @(Get-Process -Name EtG -ErrorAction SilentlyContinue | ForEach-Object Id)
        $receipt.completedAt = (Get-Date).ToString('o')
        $receipt | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
    }
    if ($receipt.childExit -ne 0) { throw 'Native case failed; inspect the independent receipt.' }
}
$receipt | ConvertTo-Json -Depth 8
