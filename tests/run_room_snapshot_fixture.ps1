#requires -Version 7.0
# lane #297-a1/#297-a3 tests-only runner: room enemy snapshot / rewind / respawn fixture.
# Implemented on the #236-a1 skeleton. Self-written; no code/resource from
# ETG-Gameplay-Dashboard (GPL-3.0-only) is copied or loaded.
# Modes (exclusive): -List | -ValidateOnly | -CompileOnly | -PlanOnly |
#                    -AggregateResult <path> | -AggregateSuite <path> | -LaunchGame [-DryRun] |
#                    -SanityLaunch [-DryRun]
# This file never launches the game unless -LaunchGame is given together with a prometheus
# native window id, a retained candidate manifest and an external-monitoring record, or
# -SanityLaunch is given explicitly (isolation sanity window: A side only, no product receipts).
# lane #297-a2: every path value on the child argv is quoted. Start-Process joins -ArgumentList
# with single spaces and does not quote array items, so an unquoted path containing spaces
# truncated --doorstop-target to "...\common\Enter" and silently ran the vanilla game without
# BepInEx (exactly how native windows w1/w2 failed).
[CmdletBinding()]
param(
    [ValidateSet("room","boss")][string]$Mode = "room",
    [ValidateSet("snapshot","rewind","respawn","intro")][string]$Action = "snapshot",
    [string]$Actions,
    [ValidateRange(3,20)][int]$Repeat = 3,
    [ValidateSet("actor","observer")][string]$RoleMode = "actor",
    [ValidateSet("off","on","mid")][string]$SkipPath = "off",
    [ValidateRange(0,5)][int]$MidPhase = 2,
    [ValidateSet("A","B")][string]$RoleRecord = "A",
    [ValidateSet("room","native")][string]$CameraView = "room",
    [ValidateRange(1,60)][single]$Seconds = 8,
    [ValidateRange(1,240)][int]$ObserveFrames = 30,
    [ValidateRange(1025,65533)][int]$BasePort = 19441,
    # #297-a3 hard gate 2: no window wait may use a short fixed deadline. The single window
    # deadline is >=300 s (default 600 s) and a diagnostic line is printed every 5 s.
    [ValidateRange(300,900)][int]$TimeoutSeconds = 600,
    [int]$Seed = 297297,
    [string]$OutputDirectory,
    [string]$CandidateManifest,
    [string]$FixtureDll,
    [string]$ExternalMonitoringRecord,
    [string]$NativeWindowId,
    [string]$Python = "python",
    [string]$AggregateResult,
    [string]$AggregateSuite,
    [string]$Roles = "A,B",
    [switch]$List,
    [switch]$ValidateOnly,
    [switch]$CompileOnly,
    [switch]$PlanOnly,
    [switch]$LaunchGame,
    [switch]$UserAuthorizedLive,
    [switch]$SaveProtectionWaived,
    [switch]$SanityLaunch,
    [string]$SanityRunId,
    [ValidateRange(30,120)][int]$SanityTimeoutSeconds = 90,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$fixtureSource = Join-Path $PSScriptRoot "RealPlayRoomSnapshotFixture.cs"
$dtoSource = Join-Path $PSScriptRoot "RoomSnapshotReceipt.cs"
$runnerSource = Join-Path $PSScriptRoot "run_room_snapshot_fixture.ps1"
$catalogPath = Join-Path $PSScriptRoot "fixtures/room-snapshot/cases.json"
$schemaPath = Join-Path $PSScriptRoot "fixtures/room-snapshot/room-snapshot.schema.json"
$analyzerPath = Join-Path $PSScriptRoot "analyze_room_snapshot.py"

$modeCount = @($List, $ValidateOnly, $CompileOnly, $PlanOnly, $LaunchGame, $SanityLaunch,
    [bool]$AggregateResult, [bool]$AggregateSuite).Where({ $_ }).Count
if ($modeCount -gt 1) {
    throw "Select one mode: List, ValidateOnly, CompileOnly, PlanOnly, AggregateResult, AggregateSuite, LaunchGame, SanityLaunch."
}
if ($CameraView -cne "room") { throw "cameraView must be room for lane 297-a1 (Lead room-wide rule)." }
if ($Mode -eq "room" -and $Action -eq "intro") { throw "intro is boss-side only (#298); use -Mode boss." }
if ($Action -ne "intro" -and ($SkipPath -ne "off" -or $MidPhase -ne 2)) {
    throw "SkipPath/MidPhase are only valid with -Action intro."
}

function Get-FileSha256([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToUpperInvariant()
}
function Write-JsonFile([string]$Path, $Value) {
    $Value | ConvertTo-Json -Depth 40 | Set-Content -LiteralPath $Path -Encoding utf8NoBOM
}
function Assert-UnderProject([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    $root = [IO.Path]::GetFullPath($project).TrimEnd([char]92) + [char]92
    if (-not $full.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Path is outside the repository: $full"
    }
    return $full
}
function Resolve-ActionList {
    $source = if (-not [string]::IsNullOrEmpty($Actions)) { $Actions } else { $Action }
    $list = @($source.Split(',') | ForEach-Object { $_.Trim().ToLowerInvariant() } | Where-Object { $_ })
    if ($list.Count -eq 0) { throw "Empty action list." }
    foreach ($item in $list) {
        if ($item -notin @('snapshot','rewind','respawn','intro')) { throw "Unknown action: $item" }
    }
    if ($Mode -eq 'room' -and $list -contains 'intro') { throw "intro is boss-side only." }
    return @($list | Select-Object -Unique)
}
function Get-References {
    $managed = Join-Path $game "EtG_Data/Managed"
    $references = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
        'Assembly-CSharp-firstpass.dll','PlayMaker.dll','UnityEngine.dll','UnityEngine.CoreModule.dll',
        'UnityEngine.PhysicsModule.dll','UnityEngine.Physics2DModule.dll','UnityEngine.AnimationModule.dll',
        'UnityEngine.ParticleSystemModule.dll','UnityEngine.JSONSerializeModule.dll',
        'UnityEngine.ScreenCaptureModule.dll') | ForEach-Object { Join-Path $managed $_ }
    $references += @((Join-Path $game 'BepInEx/core/BepInEx.dll'), (Join-Path $game 'BepInEx/core/0Harmony.dll'))
    foreach ($reference in $references) {
        if (-not (Test-Path -LiteralPath $reference)) { throw "Missing reference: $reference" }
    }
    return $references
}
function Read-Cases {
    if (-not (Test-Path -LiteralPath $catalogPath)) { throw "Case catalog not found: $catalogPath" }
    $catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json -Depth 30
    if ([int]$catalog.schema -ne 1) { throw "Unsupported case catalog schema." }
    if ([int]$catalog.issue -ne 297) { throw "Case catalog issue is not 297." }
    if ([string]$catalog.cameraView -cne 'room') { throw "Case catalog cameraView is not room." }
    return $catalog
}

function Quote-Arg([string]$Value) {
    if ([string]::IsNullOrEmpty($Value)) { return '""' }
    if ($Value.IndexOf(' ') -ge 0 -or $Value.IndexOf([char]9) -ge 0 -or $Value.IndexOf('"') -ge 0) {
        return '"' + $Value + '"'
    }
    return $Value
}

function Read-SharedText([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    try {
        $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
        try {
            $reader = [IO.StreamReader]::new($stream)
            return $reader.ReadToEnd()
        } finally { $stream.Dispose() }
    } catch { return $null }
}

function New-LaunchArguments {
    param([string]$Role, [string]$Tree, [string]$Root, [string]$IdentityPath, [string]$LogPath, [string[]]$Extra,
        [switch]$WithSession)
    $bep = Join-Path $Tree 'BepInEx'
    $arguments = @('--doorstop-enable', 'true',
        '--doorstop-target', (Quote-Arg (Join-Path $bep 'core/BepInEx.Preloader.dll')),
        '-windowed', '-screen-width', '960', '-screen-height', '540', '-screen-fullscreen', '0',
        '-etgm-snapshot-root', (Quote-Arg $Root),
        '-etgm-tag', (Quote-Arg $Role),
        '-etgm-snapshot-mode', (Quote-Arg $Mode),
        '-etgm-snapshot-actions', (Quote-Arg ($actionsList -join ',')),
        '-etgm-snapshot-repeat', ([string]$Repeat),
        '-etgm-snapshot-role-mode', (Quote-Arg $RoleMode),
        '-etgm-snapshot-roles', (Quote-Arg $Roles),
        '-etgm-snapshot-seed', ([string]$Seed),
        '-etgm-snapshot-identity', (Quote-Arg $IdentityPath),
        '-etgm-snapshot-observe-frames', ([string]$ObserveFrames),
        '-logFile', (Quote-Arg $LogPath))
    if ($WithSession) {
        # Local UDP session, mirroring the mature real-play probe argv
        # (tests/run_real_play_probe.ps1:1006-1009): A opens the host session on -BasePort,
        # B connects straight to 127.0.0.1. Without this nobody joins the lobby and the mod's
        # foyer gate (src/EtgMultiplayerFoyerGate.cs:87-111) can never start the shared run.
        if ($Role -ceq 'A') {
            $arguments += @('-etgm-autohost', '-etgm-listen', ([string]$BasePort))
        } else {
            # The probe gives every role its own listen port (18177+slot) and points the client
            # at the host port, so two processes on one machine never fight over one UDP port.
            $arguments += @('-etgm-listen', ([string]($BasePort + 1)),
                '-etgm-connect', ('127.0.0.1:' + ([string]$BasePort)))
        }
    }
    if ($null -ne $Extra -and $Extra.Count -gt 0) { $arguments += $Extra }
    return $arguments
}

function New-RoleTree {
    param([string]$Tree, [string]$Role, [string]$Run, [string]$FixtureDll, [string]$CandidatePath,
        [string]$CandidateSha, [string]$DeployedSha, [string]$FixtureSha, [string]$LaunchId)
    $bep = Join-Path $Tree 'BepInEx'
    $null = New-Item -ItemType Directory -Path (Join-Path $bep 'plugins'), (Join-Path $bep 'patchers'),
        (Join-Path $bep 'config') -Force
    Copy-Item -LiteralPath (Join-Path $game 'BepInEx/core') -Destination (Join-Path $bep 'core') -Recurse
    Copy-Item -LiteralPath $FixtureDll -Destination (Join-Path $bep 'plugins')
    Copy-Item -LiteralPath $CandidatePath -Destination (Join-Path $bep 'plugins/EtgMultiplayerMod.dll')
    $treeFixture = Join-Path $bep 'plugins/EtgRoomSnapshotFixture.dll'
    if ((Get-FileSha256 $treeFixture) -cne $FixtureSha) {
        throw ('Deployed fixture differs from the compiled input: ' + $Role)
    }
    if ((Get-FileSha256 (Join-Path $bep 'plugins/EtgMultiplayerMod.dll')) -cne $CandidateSha) {
        throw ('Deployed candidate differs from the manifest: ' + $Role)
    }
    $owned = Join-Path $Tree 'generation-probe-owned.txt'
    [IO.File]::WriteAllText($owned, $Run)
    $identityPath = Join-Path $Tree 'input-identity.json'
    Write-JsonFile $identityPath ([ordered]@{
        launchId = $LaunchId
        candidateSha256 = $CandidateSha
        deployedSha256 = $DeployedSha
        fixtureSha256 = $FixtureSha
    })
    return $identityPath
}

function Wait-LaunchChain {
    param([string]$Tree, [string]$Role, [int]$Seconds = 30)
    $started = Get-Date
    $deadline = $started.AddSeconds($Seconds)
    $logPath = Join-Path $Tree 'BepInEx/LogOutput.log'
    $chain = $false
    $fixture = $false
    while ((Get-Date) -lt $deadline) {
        $text = Read-SharedText $logPath
        if ($text) {
            if (-not $chain -and $text -match 'Chainloader started') { $chain = $true }
            if (-not $fixture -and $text -match 'Loading \[Room Snapshot Fixture') { $fixture = $true }
            if ($chain -and $fixture) { break }
        }
        Start-Sleep -Milliseconds 200
    }
    $text = Read-SharedText $logPath
    $tail = @()
    if ($text) { $tail = @((@($text -split "\r?\n")) | Select-Object -Last 20) }
    $bytes = 0
    if (Test-Path -LiteralPath $logPath) { $bytes = (Get-Item -LiteralPath $logPath).Length }
    return [ordered]@{
        schema = 1
        lane = '297-a2'
        role = $Role
        tree = $Tree
        log = $logPath
        logExists = [bool](Test-Path -LiteralPath $logPath)
        logBytes = $bytes
        chainloaderStarted = $chain
        fixtureLoadingSeen = $fixture
        waitedSeconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 2)
        logTail = $tail
        status = $(if ($chain -and $fixture) { 'LAUNCH_CHAIN_OK' } else { 'LAUNCH_CHAIN_MISSING' })
        timestamp = (Get-Date).ToString('o')
    }
}

# ---- #297-a3 two-process orchestration helpers -----------------------------------------------
# The runner never guesses a peer's state from a log tail: the fixture republishes the seven
# values the hard gate names (menuFound/hasGameManager/isLoading/initialized/foyerMask/roster/
# hosting/peers) plus its stage, and the runner prints them every 5 s.
function Read-SessionStatus {
    param([string]$Tree, [string]$Role)
    if ([string]::IsNullOrEmpty($Tree) -or [string]::IsNullOrEmpty($Role)) { return $null }
    $path = Join-Path $Tree ('session-status-' + $Role + '.json')
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    try {
        $text = Read-SharedText $path
        if ([string]::IsNullOrEmpty($text)) { return $null }
        return ($text | ConvertFrom-Json -Depth 20)
    } catch { return $null }
}

function Format-SessionStatus {
    param($Status, [string]$Role, $RoleRecord)
    if ($null -eq $Status) {
        # A launched process has no session-status file for the first frames. Saying "[missing]"
        # while the same line prints "exit running" contradicts itself (gob3e4 first diag line),
        # so an absent file is worded by what is actually known.
        $exitText = Get-RoleExitText -RoleRecord $RoleRecord
        $pidText = if ($null -ne $RoleRecord -and $null -ne $RoleRecord.process) { [string]$RoleRecord.process.Id } else { '?' }
        return ($Role + '[no-status-yet,pid=' + $pidText + ',exit=' + $exitText + ']')
    }
    $named = @('menuFound','hasGameManager','isLoading','initialized','foyerMask','roster','hosting','peers')
    $parts = @()
    foreach ($key in $named) {
        $property = $Status.PSObject.Properties[$key]
        if ($null -eq $property) { $parts += ($key + '=?') } else { $parts += ($key + '=' + [string]$property.Value) }
    }
    $fields = @(
        ('state=' + [string]$Status.state)
        ('stage=' + [string]$Status.stage)
        ('isClient=' + [string]$Status.isClient)
        ('mySlot=' + [string]$Status.mySlot)
        ('sessionStarted=' + [string]$Status.sessionStarted)
        ('isFoyer=' + [string]$Status.isFoyer)
        ('lastStageAge=' + [string]$Status.lastStageAgeSeconds)
        ('listenPort=' + [string]$Status.listenPort)
        ($parts -join ',')
        ('history=' + [string]$Status.historyWriteCount + '/' + [string]$Status.historyReadCount)
    )
    return ($Role + '[' + ($fields -join ',') + ']')
}

function Get-RoleExitText {
    param($RoleRecord)
    if ($null -eq $RoleRecord) { return 'not-started' }
    try {
        if (-not $RoleRecord.process.HasExited) { return 'running' }
        return [string]$RoleRecord.process.ExitCode
    } catch { return 'unknown' }
}

function Get-RoleReadyText {
    param($RoleRecord, [string]$Role)
    if ($null -eq $RoleRecord) { return 'not-started' }
    try {
        if (Test-Path -LiteralPath (Join-Path $RoleRecord.tree ('fixture-ready-' + $Role + '.txt'))) { return 'lobby' }
        return '-'
    } catch { return '?' }
}

# Failure strings must carry values (hard gate 2): this is the shared value suffix.
function Get-FailureValues {
    param($RoleRecords)
    $parts = @()
    foreach ($role in @('A','B')) {
        $rec = @($RoleRecords | Where-Object { $_.role -eq $role }) | Select-Object -First 1
        if ($null -eq $rec) { $parts += ($role + '[not-started]'); continue }
        $status = Read-SessionStatus -Tree $rec.tree -Role $role
        if ($null -eq $status) {
            $parts += ($role + '[no-status,exit=' + (Get-RoleExitText -RoleRecord $rec) + ',ready=' + (Get-RoleReadyText -RoleRecord $rec -Role $role) + ']')
            continue
        }
        $fields = @(
            ('state=' + [string]$status.state)
            ('stage=' + [string]$status.stage)
            ('menuFound=' + [string]$status.menuFound)
            ('initialized=' + [string]$status.initialized)
            ('isFoyer=' + [string]$status.isFoyer)
            ('foyerMask=' + [string]$status.foyerMask)
            ('roster=' + [string]$status.roster)
            ('hosting=' + [string]$status.hosting)
            ('peers=' + [string]$status.peers)
            ('mySlot=' + [string]$status.mySlot)
            ('sessionStarted=' + [string]$status.sessionStarted)
            ('partyDoor=' + [string]$status.partyDoor)
            ('hasRoom=' + [string]$status.hasRoom)
            ('roomName=' + [string]$status.roomName)
            ('lastStageAge=' + [string]$status.lastStageAgeSeconds)
            ('exit=' + (Get-RoleExitText -RoleRecord $rec))
            ('ready=' + (Get-RoleReadyText -RoleRecord $rec -Role $role))
        )
        $parts += ($role + '[' + ($fields -join ',') + ']')
    }
    return ($parts -join ' ')
}

function Write-WindowDiag {
    param([string]$Run, [datetime]$StartedAt, $RoleRecords, [string]$Phase)
    $seconds = [math]::Round(((Get-Date) - $StartedAt).TotalSeconds, 1)
    $parts = @()
    $ready = @()
    $exits = @()
    foreach ($role in @('A','B')) {
        $rec = @($RoleRecords | Where-Object { $_.role -eq $role }) | Select-Object -First 1
        $status = $null
        if ($null -ne $rec) { $status = Read-SessionStatus -Tree $rec.tree -Role $role }
        $parts += (Format-SessionStatus -Status $status -Role $role -RoleRecord $rec)
        $ready += ($role + ':' + (Get-RoleReadyText -RoleRecord $rec -Role $role))
        $exits += ($role + ':' + (Get-RoleExitText -RoleRecord $rec))
    }
    $line = ('diag t={0}s phase={1} {2} {3} ready {4} exit {5}' -f $seconds, $Phase, $parts[0], $parts[1], ($ready -join ' '), ($exits -join ' '))
    try { Add-Content -LiteralPath (Join-Path $Run 'window-diag.log') -Value $line -Encoding utf8NoBOM } catch { }
    # Returned (not written) so the caller decides between printing and embedding it in a failure
    # string; a swallowed diagnostic line would be no evidence at all.
    return $line
}

function Start-RoleProcess {
    param([string]$Role, [string]$Run, [string]$Root, [string]$FixtureDll, $Manifest,
        [string]$CandidateSha, [string]$DeployedSha, [string]$FixtureSha, [string]$NativeWindowId)
    $tree = Join-Path $Root $Role
    $identityPath = New-RoleTree -Tree $tree -Role $Role -Run $Run -FixtureDll $FixtureDll -CandidatePath $Manifest.retained.path -CandidateSha $CandidateSha -DeployedSha $DeployedSha -FixtureSha $FixtureSha -LaunchId $NativeWindowId
    $logPath = Join-Path $tree 'player.log'
    $arguments = New-LaunchArguments -Role $Role -Tree $tree -Root $Root -IdentityPath $identityPath -LogPath $logPath -WithSession
    $process = Start-Process -FilePath (Join-Path $game 'EtG.exe') -WorkingDirectory $tree -ArgumentList $arguments -PassThru -WindowStyle Hidden
    return [pscustomobject]@{
        role = $Role; process = $process; tree = $tree; argv = $arguments; identity = $identityPath
        chain = $null; chainLogTail = @(); firstSeen = [DateTime]::UtcNow
    }
}

function Update-LaunchChain {
    param($RoleRecord, [string]$Run)
    if ($null -eq $RoleRecord -or $null -ne $RoleRecord.chain) { return $null }
    $logPath = Join-Path $RoleRecord.tree 'BepInEx/LogOutput.log'
    $text = Read-SharedText $logPath
    $chain = [bool]($text -and ($text -match 'Chainloader started'))
    $fixture = [bool]($text -and ($text -match 'Loading \[Room Snapshot Fixture'))
    if (-not ($chain -and $fixture)) { return $null }
    $RoleRecord.chain = 'LAUNCH_CHAIN_OK'
    $tail = @()
    if ($text) { $tail = @((@($text -split "\r?\n")) | Select-Object -Last 20) }
    $row = [ordered]@{
        schema = 1; lane = '297-a3'; role = $RoleRecord.role; tree = $RoleRecord.tree; log = $logPath
        logBytes = $(if (Test-Path -LiteralPath $logPath) { (Get-Item -LiteralPath $logPath).Length } else { 0 })
        chainloaderStarted = $true; fixtureLoadingSeen = $true
        waitedSeconds = [math]::Round(((Get-Date) - $RoleRecord.firstSeen).TotalSeconds, 2)
        logTail = $tail; status = 'LAUNCH_CHAIN_OK'; timestamp = (Get-Date).ToString('o')
    }
    Write-JsonFile (Join-Path $Run ('launch-chain-' + $RoleRecord.role + '.json')) $row
    return ('LAUNCH_CHAIN_OK role=' + $RoleRecord.role + ' waited=' + $row.waitedSeconds + 's logBytes=' + $row.logBytes)
}

$actionsList = Resolve-ActionList
$catalog = Read-Cases
$cases = @()
for ($repeatIndex = 0; $repeatIndex -lt $Repeat; $repeatIndex++) {
    foreach ($actionName in $actionsList) {
        $cases += [ordered]@{
            caseId = ("$actionName-r$repeatIndex")
            action = $actionName
            repeatIndex = $repeatIndex
            issue = $(if ($Mode -eq 'boss') { 298 } else { 297 })
            cameraView = 'room'
        }
    }
}

if ($List) {
    [pscustomobject]@{
        lane = '297-a3'
        fixture = 'RealPlayRoomSnapshotFixture.cs'
        dto = 'RoomSnapshotReceipt.cs'
        modes = @('snapshot','rewind','respawn','intro')
        actions = $actionsList
        repeats = $Repeat
        caseCountPerRole = $cases.Count
        cameraView = 'room'
        catalogSchema = [int]$catalog.schema
        nativeUnityExecution = $false
        productAcceptance = $false
    } | ConvertTo-Json -Depth 6
    return
}

if ($ValidateOnly) {
    foreach ($path in @($fixtureSource,$dtoSource,$catalogPath,$schemaPath,$analyzerPath)) {
        if (-not (Test-Path -LiteralPath $path)) { throw "Missing input: $path" }
    }
    $schema = Get-Content -LiteralPath $schemaPath -Raw | ConvertFrom-Json -Depth 40
    if (-not $schema.'$schema') { throw "Schema has no dollar-schema marker." }
    [pscustomobject]@{
        status = 'INPUT_VALIDATED_NOT_RUN'
        lane = '297-a3'
        mode = $Mode
        actions = $actionsList
        repeats = $Repeat
        caseCountPerRole = $cases.Count
        cameraView = $CameraView
        catalogSha256 = (Get-FileSha256 $catalogPath)
        schemaSha256 = (Get-FileSha256 $schemaPath)
        fixtureSourceSha256 = (Get-FileSha256 $fixtureSource)
        dtoSha256 = (Get-FileSha256 $dtoSource)
        analyzerSha256 = (Get-FileSha256 $analyzerPath)
        deployedSha256 = (Get-FileSha256 (Join-Path $game 'BepInEx/plugins/EtgMultiplayerMod.dll'))
        nativeUnityExecution = $false
        productAcceptance = $false
    } | ConvertTo-Json -Depth 6
    return
}

if ($CompileOnly) {
    $run = if (-not [string]::IsNullOrEmpty($OutputDirectory)) { [IO.Path]::GetFullPath($OutputDirectory) }
        else { Join-Path $project ("build/lane-297-a3/compile-" + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
    $run = Assert-UnderProject $run
    if (Test-Path -LiteralPath $run) { throw "OutputDirectory must be fresh: $run" }
    $inputs = Join-Path $run 'inputs'
    $null = New-Item -ItemType Directory -Path $inputs -Force
    $sources = [ordered]@{}
    foreach ($source in @($fixtureSource,$dtoSource,$catalogPath,$schemaPath,$runnerSource)) {
        $name = Split-Path -Leaf $source
        $destination = Join-Path $inputs $name
        Copy-Item -LiteralPath $source -Destination $destination
        $sources[$name] = [ordered]@{ source = $source; sha256 = (Get-FileSha256 $source); frozenSha256 = (Get-FileSha256 $destination) }
    }
    $references = Get-References
    $referenceRows = @($references | ForEach-Object { [ordered]@{ path = $_; sha256 = (Get-FileSha256 $_) } })
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if (-not (Test-Path -LiteralPath $compiler)) { throw "csc.exe not found: $compiler" }
    $dll = Join-Path $run 'EtgRoomSnapshotFixture.dll'
    $compileArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5',
        '-target:library',"-out:$dll")
    $compileArgs += @((Join-Path $inputs 'RoomSnapshotReceipt.cs'), (Join-Path $inputs 'RealPlayRoomSnapshotFixture.cs'))
    $compileArgs += $references | ForEach-Object { "-r:$_" }
    $compileLog = @(& $compiler @compileArgs 2>&1)
    $compileCode = $LASTEXITCODE
    $logPath = Join-Path $run 'compile.log'
    [IO.File]::WriteAllText($logPath, (($compileLog -join [Environment]::NewLine) + [Environment]::NewLine), [Text.UTF8Encoding]::new($false))
    $parseErrors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseFile($runnerSource, [ref]$null, [ref]$parseErrors)
    $parseErrorCount = @($parseErrors).Count
    $record = [ordered]@{
        schema = 1
        lane = '297-a3'
        issue = 297
        status = $(if ($compileCode -eq 0 -and $parseErrorCount -eq 0) { 'COMPILE_ONLY_PASS' } else { 'COMPILE_ONLY_FAIL' })
        exitCode = $compileCode
        command = ('csc ' + ($compileArgs -join ' '))
        compiler = $compiler
        compilerSha256 = (Get-FileSha256 $compiler)
        sources = $sources
        references = $referenceRows
        output = $dll
        outputSha256 = (Get-FileSha256 $dll)
        log = $logPath
        psParseErrorCount = $parseErrorCount
        psParseErrors = @($parseErrors | ForEach-Object { $_.ToString() })
        nativeUnityExecution = $false
        productAcceptance = $false
        timestamp = (Get-Date).ToString('o')
    }
    Write-JsonFile (Join-Path $run 'compile-result.json') $record
    Write-Output ($record.status + ' exit=' + $compileCode + ' psParseErrors=' + $parseErrorCount + ' out=' + $run)
    if ($compileCode -ne 0) { throw ("Fixture compile failed: " + ($compileLog -join [Environment]::NewLine)) }
    if ($parseErrorCount -ne 0) { throw "Runner has PowerShell parse errors." }
    return
}

if ($PlanOnly) {
    $run = if (-not [string]::IsNullOrEmpty($OutputDirectory)) { [IO.Path]::GetFullPath($OutputDirectory) }
        else { Join-Path $project ("build/lane-297-a3/plan-" + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
    $run = Assert-UnderProject $run
    $null = New-Item -ItemType Directory -Path $run -Force
    $rolesList = @($Roles.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $perRoleSeconds = 5 * $cases.Count
    $estimatedWindowSeconds = 60 + $perRoleSeconds + 60
    $plan = [ordered]@{
        schema = 1
        lane = '297-a3'
        issue = 297
        nativeWindowPlan = [ordered]@{
            windowId = $NativeWindowId
            roles = $rolesList
            roleMode = $RoleMode
            perRoleCases = $cases.Count
            totalCases = $cases.Count * $rolesList.Count
            repeats = $Repeat
            actions = $actionsList
            estimatedPerRoleSeconds = $perRoleSeconds
            estimatedWindowSeconds = $estimatedWindowSeconds
            timeoutSeconds = $TimeoutSeconds
            cameraView = 'room'
            productAcceptance = $false
            externalMonitoring = 'required: Very Sleepy attach before target frame; record duration/samples/coverageFrames; otherwise UNCOVERED(no-coverage)'
            fixtureDll = $FixtureDll
            candidateManifest = $CandidateManifest
        }
        cases = $cases
        fixtureSourceSha256 = (Get-FileSha256 $fixtureSource)
        dtoSha256 = (Get-FileSha256 $dtoSource)
        catalogSha256 = (Get-FileSha256 $catalogPath)
        schemaSha256 = (Get-FileSha256 $schemaPath)
        nativeUnityExecution = $false
    }
    Write-JsonFile (Join-Path $run 'native-window-plan.json') $plan
    Write-Output ('PLAN_ONLY cases=' + $cases.Count + ' roles=' + ($rolesList -join ',') + ' estimatedWindowSeconds=' + $estimatedWindowSeconds + ' out=' + $run)
    return
}

function Test-Receipt([string]$Path) {
    $receipt = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -Depth 40
    $required = 'schema','issue','runId','suiteRunId','caseId','action','status','argv',
        'candidateSha256','fixtureSha256','cameraView','windowStartFrame','windowEndFrame','windowFrames',
        'roleA','roleB','observationDrops','inputRestored','nativeUnityExecution','productAcceptance',
        'snapshots','diffs','negativeControls','uncovered'
    $missing = @($required | Where-Object { -not ($receipt.PSObject.Properties.Name -contains $_) })
    if ($missing.Count -gt 0) { throw ('Receipt missing fields: ' + ($missing -join ',')) }
    if ([int]$receipt.schema -ne 1) { throw 'Unsupported receipt schema.' }
    if ([int]$receipt.issue -ne 297) { throw 'Receipt issue is not 297.' }
    if ([string]$receipt.cameraView -cne 'room') { throw 'Receipt cameraView is not room.' }
    if ([bool]$receipt.productAcceptance) { throw 'Receipt claims product acceptance.' }
    if ([string]$receipt.inputRestored -cne 'NA') { throw 'Receipt inputRestored must be NA for this fixture.' }
    if ([string]$receipt.status -notmatch '^(SNAPSHOT_OBSERVED|INVALID\(.+\))$') { throw ('Receipt status is not classified: ' + $receipt.status) }
    if (-not ($receipt.uncovered -is [array])) { throw 'Receipt uncovered is not an array.' }
    if ([string]$receipt.candidateSha256 -notmatch '^[0-9A-Fa-f]{64}$') { throw 'Receipt candidateSha256 is invalid.' }
    if ([string]$receipt.fixtureSha256 -notmatch '^[0-9A-Fa-f]{64}$') { throw 'Receipt fixtureSha256 is invalid.' }
    if (@($receipt.snapshots).Count -eq 0) { throw 'Receipt has no snapshots.' }
    foreach ($control in @($receipt.negativeControls)) {
        if (-not [bool]$control.passed) { throw ('Negative control did not fail as expected: ' + $control.name) }
    }
    foreach ($snapshot in @($receipt.snapshots)) {
        if ([string]$snapshot.sha256 -notmatch '^[0-9A-Fa-f]{64}$') { throw 'Snapshot sha256 is invalid.' }
        $snapshotPath = Join-Path (Split-Path -Parent $Path) ([string]$snapshot.path)
        if (-not (Test-Path -LiteralPath $snapshotPath)) { throw ('Snapshot missing: ' + $snapshotPath) }
        if ((Get-FileSha256 $snapshotPath) -cne ([string]$snapshot.sha256).ToUpperInvariant()) {
            throw ('Snapshot sha256 mismatch: ' + $snapshotPath)
        }
    }
    return $receipt
}

if ($AggregateResult) {
    $path = [IO.Path]::GetFullPath($AggregateResult)
    if (-not (Test-Path -LiteralPath $path)) { throw "Result file not found: $path" }
    $receipt = Test-Receipt $path
    [pscustomobject]@{
        status = 'RECEIPT_VALIDATED'
        issue = $receipt.issue
        runId = $receipt.runId
        caseId = $receipt.caseId
        snapshots = @($receipt.snapshots).Count
        diffs = @($receipt.diffs).Count
        uncovered = @($receipt.uncovered).Count
        productAcceptance = $false
    } | ConvertTo-Json -Depth 6
    return
}

if ($AggregateSuite) {
    $path = [IO.Path]::GetFullPath($AggregateSuite)
    if (-not (Test-Path -LiteralPath $path)) { throw "Suite result not found: $path" }
    $suite = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json -Depth 40
    $required = 'schema','issue','suiteRunId','status','argv','cameraView','candidateSha256','fixtureSha256',
        'windowStartFrame','windowEndFrame','windowFrames','repeatsRequested','cases','uncovered'
    $missing = @($required | Where-Object { -not ($suite.PSObject.Properties.Name -contains $_) })
    if ($missing.Count -gt 0) { throw ('Suite receipt missing fields: ' + ($missing -join ',')) }
    if ([int]$suite.schema -ne 1) { throw 'Unsupported suite schema.' }
    if ([int]$suite.issue -ne 297) { throw 'Suite issue is not 297.' }
    if ([string]$suite.cameraView -cne 'room') { throw 'Suite cameraView is not room.' }
    if ([bool]$suite.productAcceptance) { throw 'Suite claims product acceptance.' }
    $caseRows = @($suite.cases)
    if ($caseRows.Count -ne $cases.Count) {
        throw ('Suite case count mismatch: expected ' + $cases.Count + ' got ' + $caseRows.Count)
    }
    $receipts = @()
    foreach ($caseRow in $caseRows) {
        $casePath = Join-Path (Split-Path -Parent $path) ([string]$caseRow.receiptPath)
        if (-not (Test-Path -LiteralPath $casePath)) { throw ('Case receipt missing: ' + $casePath) }
        $receipt = Test-Receipt $casePath
        if ([string]$receipt.caseId -cne [string]$caseRow.caseId) { throw 'Case id mismatch.' }
        if ([string]$receipt.status -cne 'SNAPSHOT_OBSERVED') { throw ('Case not observed: ' + $receipt.caseId + ' ' + $receipt.status) }
        $receipts += $receipt
    }
    foreach ($actionName in $actionsList) {
        $count = @($receipts | Where-Object { [string]$_.action -ceq $actionName }).Count
        if ($count -lt 3) { throw ('Action ' + $actionName + ' has fewer than 3 repeat receipts: ' + $count) }
    }
    $analysisPath = Join-Path (Split-Path -Parent $path) 'analysis.json'
    $analysisExit = -1
    $analysisLog = @()
    if (Test-Path -LiteralPath $analyzerPath) {
        $analysisLog = @(& $Python $analyzerPath --suite $path --out $analysisPath 2>&1)
        $analysisExit = $LASTEXITCODE
    }
    # #297-a3 product-window criteria: three independent rows written by the fixture
    # (root/<role>/criteria-<role>.json). Reported here per role; a row that cannot be evaluated
    # carries passed=false with an UNCOVERED(reason) string instead of a silent pass.
    $criteriaPath = Join-Path (Split-Path -Parent $path) ('criteria-' + $(if ($suite.roleA) { 'A' } else { 'B' }) + '.json')
    $criteriaRows = @()
    if (Test-Path -LiteralPath $criteriaPath) {
        $criteriaDoc = (Read-SharedText $criteriaPath | ConvertFrom-Json -Depth 20)
        foreach ($row in @($criteriaDoc.criteria)) {
            $criteriaRows += [ordered]@{ id = [string]$row.id; repeatIndex = [int]$row.repeatIndex; passed = [bool]$row.passed; observed = [string]$row.observed; reason = [string]$row.reason }
            Write-Output ('CRITERIA id=' + [string]$row.id + ' repeat=' + [string]$row.repeatIndex + ' passed=' + [string]$row.passed + ' observed=' + [string]$row.observed)
        }
    } else {
        $criteriaRows += [ordered]@{ id = 'missing'; repeatIndex = -1; passed = $false; observed = 'criteria file absent'; reason = 'INVALID(fixture:empty-list)' }
    }
    $aggregate = [ordered]@{
        schema = 1
        lane = '297-a3'
        issue = 297
        status = $(if ($analysisExit -eq 0) { 'SUITE_AGGREGATED' } else { 'SUITE_ANALYSIS_FAILED' })
        suiteResult = $path
        suiteResultSha256 = (Get-FileSha256 $path)
        suiteRunId = $suite.suiteRunId
        cases = $caseRows
        actions = $actionsList
        repeats = $Repeat
        analysis = [ordered]@{ exitCode = $analysisExit; output = $analysisPath; log = @($analysisLog | ForEach-Object { "$_" }) }
        criteria = @($criteriaRows)
        criteriaPath = $criteriaPath
        cameraView = 'room'
        nativeUnityExecution = [bool]$suite.nativeUnityExecution
        productAcceptance = $false
        timestamp = (Get-Date).ToString('o')
    }
    Write-JsonFile (Join-Path (Split-Path -Parent $path) 'suite-aggregate.json') $aggregate
    Write-Output ($aggregate.status + ' cases=' + $caseRows.Count + ' analysisExit=' + $analysisExit)
    if ($analysisExit -ne 0) { throw 'Independent analyzer rejected the suite.' }
    return
}

if ($LaunchGame) {
    if ([string]::IsNullOrEmpty($NativeWindowId)) {
        throw 'LaunchGame requires -NativeWindowId (prometheus native window id).'
    }
    if ([string]::IsNullOrEmpty($CandidateManifest)) {
        throw 'LaunchGame requires -CandidateManifest from tools/build_review_candidate.ps1 -RetainCandidate.'
    }
    if ([string]::IsNullOrEmpty($FixtureDll) -or -not (Test-Path -LiteralPath $FixtureDll)) {
        throw 'LaunchGame requires -FixtureDll from a -CompileOnly run.'
    }
    if ([string]::IsNullOrEmpty($ExternalMonitoringRecord) -or -not (Test-Path -LiteralPath $ExternalMonitoringRecord)) {
        throw 'LaunchGame requires -ExternalMonitoringRecord (Lead hard order: native runs must record external monitoring).'
    }
    if ($UserAuthorizedLive -and -not $LaunchGame) { throw 'UserAuthorizedLive requires LaunchGame.' }
    if ($SaveProtectionWaived -and -not $UserAuthorizedLive) { throw 'Save protection waiver requires UserAuthorizedLive.' }
    if (-not $DryRun -and -not $UserAuthorizedLive) {
        throw 'Real LaunchGame requires -UserAuthorizedLive (native test authorization).'
    }
    if (-not $DryRun -and -not $SaveProtectionWaived) {
        throw 'Real LaunchGame requires -SaveProtectionWaived: this runner implements no save backup/restore.'
    }
    $rolesList = @($Roles.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    if ($rolesList.Count -eq 0 -or @($rolesList | Where-Object { $_ -notin @('A','B') }).Count -gt 0) {
        throw 'Roles must be a subset of A,B.'
    }
    foreach ($sessionPort in @($BasePort, ($BasePort + 1))) {
        $portProbe = New-Object Net.Sockets.UdpClient
        try { $portProbe.Client.Bind((New-Object Net.IPEndPoint([Net.IPAddress]::Any, $sessionPort))) }
        catch { throw ('Session port is not free: ' + $sessionPort + ' (' + $_.Exception.Message + ')') }
        finally { $portProbe.Dispose() }
    }
    $run = if (-not [string]::IsNullOrEmpty($OutputDirectory)) { [IO.Path]::GetFullPath($OutputDirectory) }
        else { Join-Path $project ("build/lane-297-a3/window-" + $NativeWindowId + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
    $run = Assert-UnderProject $run
    if (Test-Path -LiteralPath $run) { throw "OutputDirectory must be fresh: $run" }
    $manifest = Get-Content -LiteralPath $CandidateManifest -Raw | ConvertFrom-Json -Depth 40
    if ($manifest.ok -ne $true -or $manifest.drift -ne $false -or -not $manifest.retained.path) {
        throw 'Candidate manifest is not a retained, drift-free build receipt.'
    }
    $candidateSha = ([string]$manifest.retained.sha256).ToUpperInvariant()
    if ($candidateSha -notmatch '^[0-9A-F]{64}$') { throw 'Candidate manifest sha256 is invalid.' }
    if ((Get-FileSha256 $manifest.retained.path) -ne $candidateSha) { throw 'Candidate bytes differ from manifest.' }
    $deployedSha = (Get-FileSha256 (Join-Path $game 'BepInEx/plugins/EtgMultiplayerMod.dll'))
    $fixtureSha = Get-FileSha256 $FixtureDll
    $launchPlan = [ordered]@{
        schema = 1
        lane = '297-a3'
        issue = 297
        nativeWindowId = $NativeWindowId
        roles = $rolesList
        roleMode = $RoleMode
        actions = $actionsList
        repeat = $Repeat
        casesPerRole = $cases.Count
        totalCases = $cases.Count * $rolesList.Count
        candidateSha256 = $candidateSha
        deployedSha256 = $deployedSha
        fixtureSha256 = $fixtureSha
        cameraView = 'room'
        timeoutSeconds = $TimeoutSeconds
        launchGuards = [ordered]@{
            launchGame = [bool]$LaunchGame
            dryRun = [bool]$DryRun
            userAuthorizedLive = [bool]$UserAuthorizedLive
            saveProtectionWaived = [bool]$SaveProtectionWaived
            saveBackup = 'none: this runner implements no save backup/restore; -SaveProtectionWaived records the waiver'
            outputDirectory = $run
            outputDirectoryExists = [bool](Test-Path -LiteralPath $run)
        }
        launchCommands = [ordered]@{
            A = (New-LaunchArguments -Role 'A' -Tree (Join-Path $run 'root/A') -Root (Join-Path $run 'root') -IdentityPath (Join-Path $run 'root/A/input-identity.json') -LogPath (Join-Path $run 'root/A/player.log') -WithSession)
            B = (New-LaunchArguments -Role 'B' -Tree (Join-Path $run 'root/B') -Root (Join-Path $run 'root') -IdentityPath (Join-Path $run 'root/B/input-identity.json') -LogPath (Join-Path $run 'root/B/player.log') -WithSession)
        }
        externalMonitoringRecord = [ordered]@{ path = [IO.Path]::GetFullPath($ExternalMonitoringRecord); sha256 = (Get-FileSha256 $ExternalMonitoringRecord) }
        productAcceptance = $false
    }
    if ($DryRun) {
        $launchPlan['status'] = 'DRY_RUN_NOT_LAUNCHED'
        [pscustomobject]$launchPlan | ConvertTo-Json -Depth 10
        return
    }
    if (Get-Process -Name EtG -ErrorAction SilentlyContinue) {
        throw 'Existing EtG process detected; nothing stopped or launched.'
    }
    $null = New-Item -ItemType Directory -Path $run -Force
    $root = Join-Path $run 'root'
    $roleRecords = @()
    $launchRows = @()
    $results = @()
    $criteriaSummary = @()
    $windowFailure = $null
    $startedAt = Get-Date
    $deadline = $startedAt.AddSeconds($TimeoutSeconds)
    $launchPlan['sessionPlan'] = [ordered]@{
        roles = $rolesList
        basePort = $BasePort
        roleAListenPort = $BasePort
        roleBListenPort = ($BasePort + 1)
        roleAConnect = 'autohost (no -etgm-connect)'
        roleBConnect = ('127.0.0.1:' + $BasePort)
        roleAArgs = @('-etgm-autohost', '-etgm-listen', ([string]$BasePort))
        roleBArgs = @('-etgm-listen', ([string]($BasePort + 1)), '-etgm-connect', ('127.0.0.1:' + $BasePort))
        bStartAnchor = 'role A session-status listening=true (UDP port bound)'
        roleOrder = @('A', 'B')
        timeoutSeconds = $TimeoutSeconds
        diagnosticIntervalSeconds = 5
    }
    Write-JsonFile (Join-Path $run 'launch-plan.json') ([pscustomobject]$launchPlan)
    try {
        # A first, with -etgm-autohost -etgm-listen. B is launched only after A reports a bound UDP
        # port, never after A reaches the lobby: the a2 window started B from A's lobby marker and
        # burned the whole window when A never got there.
        $recA = Start-RoleProcess -Role 'A' -Run $run -Root $root -FixtureDll $FixtureDll -Manifest $manifest -CandidateSha $candidateSha -DeployedSha $deployedSha -FixtureSha $fixtureSha -NativeWindowId $NativeWindowId
        $roleRecords += $recA
        $launchRows += [ordered]@{ role = 'A'; pid = $recA.process.Id; started = (Get-Date).ToUniversalTime().ToString('o'); argv = $recA.argv; identity = $recA.identity }
        Write-Output ('ROLE_STARTED role=A pid=' + $recA.process.Id + ' listen=' + $BasePort + ' autohost=true')
        $lastDiag = [DateTime]::MinValue
        $bStarted = $false
        while ($true) {
            $now = Get-Date
            if (($rolesList -contains 'B') -and (-not $bStarted)) {
                $aStatus = Read-SessionStatus -Tree $recA.tree -Role 'A'
                if ($null -ne $aStatus -and [string]$aStatus.listening -eq 'True') {
                    $recB = Start-RoleProcess -Role 'B' -Run $run -Root $root -FixtureDll $FixtureDll -Manifest $manifest -CandidateSha $candidateSha -DeployedSha $deployedSha -FixtureSha $fixtureSha -NativeWindowId $NativeWindowId
                    $roleRecords += $recB
                    $launchRows += [ordered]@{ role = 'B'; pid = $recB.process.Id; started = (Get-Date).ToUniversalTime().ToString('o'); argv = $recB.argv; identity = $recB.identity }
                    $bStarted = $true
                    Write-Output ('ROLE_STARTED role=B pid=' + $recB.process.Id + ' listen=' + ($BasePort + 1) + ' connect=127.0.0.1:' + $BasePort + ' anchor=A.listening state=' + [string]$aStatus.state + ' listenPort=' + [string]$aStatus.listenPort + ' historyRead=' + [string]$aStatus.historyReadCount)
                }
            }
            foreach ($rec in @($roleRecords)) {
                $chainLine = Update-LaunchChain -RoleRecord $rec -Run $run
                if (-not [string]::IsNullOrEmpty([string]$chainLine)) { Write-Output ([string]$chainLine) }
            }
            $alive = @($roleRecords | Where-Object { -not $_.process.HasExited })
            if ($alive.Count -eq 0) { break }
            if ($now -ge $deadline) {
                # Printed, not swallowed: the deadline diagnosis is the evidence for the window.
                Write-Output (Write-WindowDiag -Run $run -StartedAt $startedAt -RoleRecords $roleRecords -Phase 'deadline')
                $windowFailure = 'INVALID(window-deadline): seconds=' + $TimeoutSeconds + ' ' + (Get-FailureValues -RoleRecords $roleRecords)
                break
            }
            if (($now - $lastDiag).TotalSeconds -ge 5) {
                $lastDiag = $now
                Write-Output (Write-WindowDiag -Run $run -StartedAt $startedAt -RoleRecords $roleRecords -Phase 'running')
            }
            Start-Sleep -Milliseconds 500
        }
        Write-Output (Write-WindowDiag -Run $run -StartedAt $startedAt -RoleRecords $roleRecords -Phase 'exited')
    } catch {
        # A failure inside this handler must not skip cleanup or the result report (gob3e3 left an
        # orphan EtG because the kill loop itself hit the PowerShell variable-name collision).
        try { $windowFailure = 'INVALID(runner-exception): ' + $_.Exception.Message + ' ' + (Get-FailureValues -RoleRecords $roleRecords) }
        catch { $windowFailure = 'INVALID(runner-exception): ' + $_.Exception.Message }
        try { Write-Output (Write-WindowDiag -Run $run -StartedAt $startedAt -RoleRecords $roleRecords -Phase 'exception') }
        catch { Write-Output ('DIAG_FAILED phase=exception ' + $_.Exception.Message) }
    } finally {
        foreach ($rec in @($roleRecords)) {
            try { if ($null -ne $rec -and $null -ne $rec.process -and -not $rec.process.HasExited) { $rec.process.Kill($true) } }
            catch { Write-Output ('KILL_FAILED pid=' + [string]$rec.process.Id + ' ' + $_.Exception.Message) }
        }
    }
    # Collection is defensive too: a parse error in one role's evidence must still leave a
    # window-result.json plus a failure.json behind for the reviewer.
    try {
    foreach ($rec in $roleRecords) {
        if ($null -eq $rec.chain) {
            $logPath = Join-Path $rec.tree 'BepInEx/LogOutput.log'
            $text = Read-SharedText $logPath
            $tail = @()
            if ($text) { $tail = @((@($text -split "\r?\n")) | Select-Object -Last 20) }
            $row = [ordered]@{
                schema = 1; lane = '297-a3'; role = $rec.role; tree = $rec.tree; log = $logPath
                logExists = [bool](Test-Path -LiteralPath $logPath)
                logBytes = $(if (Test-Path -LiteralPath $logPath) { (Get-Item -LiteralPath $logPath).Length } else { 0 })
                chainloaderStarted = [bool]($text -and $text -match 'Chainloader started')
                fixtureLoadingSeen = [bool]($text -and $text -match 'Loading \[Room Snapshot Fixture')
                waitedSeconds = [math]::Round(((Get-Date) - $rec.firstSeen).TotalSeconds, 2)
                logTail = $tail; status = 'LAUNCH_CHAIN_MISSING'; timestamp = (Get-Date).ToString('o')
            }
            Write-JsonFile (Join-Path $run ('launch-chain-' + $rec.role + '.json')) $row
            if ($null -eq $windowFailure) {
                $windowFailure = 'INVALID(launch-chain): role=' + $rec.role + ' logBytes=' + $row.logBytes + ' chainloaderStarted=' + $row.chainloaderStarted + ' fixtureLoadingSeen=' + $row.fixtureLoadingSeen + ' ' + (Get-FailureValues -RoleRecords $roleRecords)
            }
        }
        $exitText = Get-RoleExitText -RoleRecord $rec
        $status = Read-SessionStatus -Tree $rec.tree -Role $rec.role
        $readyText = Get-RoleReadyText -RoleRecord $rec -Role $rec.role
        $suitePath = Join-Path $rec.tree 'suite-result.json'
        $criteriaPath = Join-Path $rec.tree ('criteria-' + $rec.role + '.json')
        $checkPath = Join-Path $rec.tree ('write-read-check-' + $rec.role + '.json')
        $suiteInfo = $null
        $suiteStatus = $null
        $aggregateCode = $null
        $aggregateLog = @()
        if (Test-Path -LiteralPath $suitePath) {
            try {
                $suite = (Read-SharedText $suitePath | ConvertFrom-Json -Depth 40)
                $suiteStatus = [string]$suite.status
                $suiteInfo = [ordered]@{ path = ('root/' + $rec.role + '/suite-result.json'); sha256 = (Get-FileSha256 $suitePath); status = $suiteStatus; cases = @($suite.cases).Count }
            } catch {
                $suiteStatus = 'UNREADABLE'
                $suiteInfo = [ordered]@{ path = ('root/' + $rec.role + '/suite-result.json'); sha256 = (Get-FileSha256 $suitePath); status = 'UNREADABLE'; cases = -1 }
                $aggregateLog = @('SUITE_UNREADABLE: ' + $_.Exception.Message)
                $aggregateCode = 1
                if ($null -eq $windowFailure) { $windowFailure = 'INVALID(fixture:suite-unreadable): role=' + $rec.role + ' ' + $_.Exception.Message }
            }
            if ($null -eq $aggregateCode) {
                try {
                    $global:LASTEXITCODE = 1
                    $aggregateLog = @(& $PSCommandPath -AggregateSuite $suitePath -Python $Python -Repeat $Repeat -Actions ($actionsList -join ',') 2>&1)
                    $aggregateCode = if ($null -eq $LASTEXITCODE) { 0 } else { $LASTEXITCODE }
                } catch {
                    $aggregateLog = @('AGGREGATE_EXCEPTION: ' + $_.Exception.Message)
                    $aggregateCode = 1
                }
            }
        } elseif ($null -eq $windowFailure) {
            $windowFailure = 'INVALID(fixture:no-suite): role=' + $rec.role + ' exit=' + $exitText + ' ' + (Get-FailureValues -RoleRecords $roleRecords)
        }
        if (($null -ne $suiteStatus) -and ($suiteStatus -ne 'SNAPSHOT_OBSERVED') -and ($null -eq $windowFailure)) {
            # Carry the fixture's own classified status (e.g. INVALID(foyer:departure-timeout:...))
            # into the window receipt instead of flattening it to INVALID(suite-status).
            $windowFailure = [string]$suiteStatus + ' ' + (Get-FailureValues -RoleRecords $roleRecords)
        }
        $roleCriteria = @()
        $criteriaSource = 'missing'
        $criteriaStatus = $null
        $criteriaReason = $null
        if (Test-Path -LiteralPath $criteriaPath) {
            $criteriaSource = 'fixture'
            try {
                $criteriaDoc = (Read-SharedText $criteriaPath | ConvertFrom-Json -Depth 20)
                $criteriaStatus = [string]$criteriaDoc.suiteStatus
                $criteriaReason = [string]$criteriaDoc.reason
                foreach ($row in @($criteriaDoc.criteria)) {
                    $roleCriteria += [ordered]@{ id = [string]$row.id; repeatIndex = [int]$row.repeatIndex; passed = [bool]$row.passed; observed = [string]$row.observed; reason = [string]$row.reason }
                    Write-Output ('CRITERIA role=' + $rec.role + ' id=' + [string]$row.id + ' repeat=' + [string]$row.repeatIndex + ' passed=' + [string]$row.passed + ' observed=' + [string]$row.observed + ' reason=' + [string]$row.reason)
                }
            } catch {
                $criteriaSource = 'unreadable'
                $criteriaReason = $_.Exception.Message
            }
        }
        if (@($roleCriteria).Count -eq 0) {
            # A role that never reached the case pipeline still reports an explicit zero, with the
            # fixture's own status/reason (PENDING when the process was killed before its suite).
            Write-Output ('CRITERIA_ZERO role=' + $rec.role + ' source=' + $criteriaSource + ' status=' + [string]$criteriaStatus + ' reason=' + [string]$criteriaReason)
        }
        $criteriaSummary += [ordered]@{ role = $rec.role; path = ('root/' + $rec.role + '/criteria-' + $rec.role + '.json'); count = @($roleCriteria).Count; source = $criteriaSource; status = $criteriaStatus; reason = $criteriaReason; items = @($roleCriteria) }
        # Departure/level-switch evidence per role: the gob3e4 window left B in the foyer while A
        # loaded the next level; these counters make that visible in the window receipt itself.
        $roleLog = Read-SharedText (Join-Path $rec.tree 'player.log')
        $stageMatches = [regex]::Matches([string]$roleLog, 'FLOOR-TRANSITION[^\r\n]*stage=([A-Za-z0-9_-]+)')
        $lastStage = if ($stageMatches.Count -gt 0) { $stageMatches[$stageMatches.Count - 1].Groups[1].Value } else { '' }
        $fingerprint = [regex]::Matches([string]$roleLog, 'FLOOR-FINGERPRINT[^\r\n]*')
        $departure = [ordered]@{
            loadNextLevel = [int]([regex]::Matches([string]$roleLog, 'LoadNextLevel')).Count
            departedFoyer = [int]([regex]::Matches([string]$roleLog, 'Departed foyer')).Count
            destination = [int]([regex]::Matches([string]$roleLog, 'destination=')).Count
            worldSeed = [int]([regex]::Matches([string]$roleLog, 'SETTING GLOBAL RUN SEED')).Count
            lobbyEvents = [int]([regex]::Matches([string]$roleLog, 'LOBBY_EVENT')).Count
            departureInitiated = [int]([regex]::Matches([string]$roleLog, '已发起出发')).Count
            waitDepartureSatisfied = [int]([regex]::Matches([string]$roleLog, 'wait foyer departure satisfied')).Count
            waitFloorReadySatisfied = [int]([regex]::Matches([string]$roleLog, 'wait floor ready satisfied')).Count
            remoteSlotEntered = [int]([regex]::Matches([string]$roleLog, 'Remote slot \d+ entered')).Count
            floorTransitionStage = $lastStage
            floorFingerprint = $(if ($fingerprint.Count -gt 0) { [string]$fingerprint[$fingerprint.Count - 1].Value } else { '' })
            state = $(if ($null -ne $status) { [string]$status.state } else { $null })
            isFoyer = $(if ($null -ne $status) { [string]$status.isFoyer } else { $null })
            isLoading = $(if ($null -ne $status) { [string]$status.isLoading } else { $null })
            hasRoom = $(if ($null -ne $status) { [string]$status.hasRoom } else { $null })
            roomName = $(if ($null -ne $status) { [string]$status.roomName } else { $null })
            peers = $(if ($null -ne $status) { [string]$status.peers } else { $null })
            lastStageAge = $(if ($null -ne $status) { [string]$status.lastStageAgeSeconds } else { $null })
        }
        Write-Output ('DEPARTURE role=' + $rec.role + ' state=' + [string]$departure.state + ' isFoyer=' + [string]$departure.isFoyer + ' isLoading=' + [string]$departure.isLoading + ' hasRoom=' + [string]$departure.hasRoom + ' room=' + [string]$departure.roomName + ' peers=' + [string]$departure.peers + ' loadNextLevel=' + $departure.loadNextLevel + ' departedFoyer=' + $departure.departedFoyer + ' destination=' + $departure.destination + ' runSeedLines=' + $departure.worldSeed + ' lobbyEvents=' + $departure.lobbyEvents + ' departureInitiated=' + $departure.departureInitiated + ' waitDepartureSatisfied=' + $departure.waitDepartureSatisfied + ' waitFloorReadySatisfied=' + $departure.waitFloorReadySatisfied + ' remoteSlotEntered=' + $departure.remoteSlotEntered + ' floorStage=' + [string]$departure.floorTransitionStage + ' fingerprint=' + [string]$departure.floorFingerprint)
        $writeReadOk = $null
        if (Test-Path -LiteralPath $checkPath) {
            $checkDoc = (Read-SharedText $checkPath | ConvertFrom-Json -Depth 20)
            $writeReadOk = -not [bool]$checkDoc.writeReadInvalid
            if ((-not $writeReadOk) -and ($null -eq $windowFailure)) {
                $windowFailure = 'INVALID(fixture:write-read): role=' + $rec.role + ' rows=' + [string]$checkDoc.rowsWriteCount + ' see root/' + $rec.role + '/write-read-check-' + $rec.role + '.json'
            }
            foreach ($checkRow in @($checkDoc.rows)) {
                Write-Output ('WRITEREAD role=' + $rec.role + ' artifact=' + [string]$checkRow.artifact + ' field=' + [string]$checkRow.field + ' write=' + [string]$checkRow.writeCount + ' read=' + [string]$checkRow.readCount + ' ok=' + [string]$checkRow.ok)
            }
        }
        if (($exitText -ne 'running') -and ($exitText -ne '0') -and ($null -eq $windowFailure)) {
            $windowFailure = 'FAIL_NATIVE(exit:' + $rec.role + '=' + $exitText + ') ' + (Get-FailureValues -RoleRecords $roleRecords)
        }
        $results += [ordered]@{
            role = $rec.role; pid = $rec.process.Id; exitCode = $exitText; ready = $readyText
            state = $(if ($null -ne $status) { [string]$status.state } else { 'missing' })
            isFoyer = $(if ($null -ne $status) { [string]$status.isFoyer } else { $null })
            peers = $(if ($null -ne $status) { [string]$status.peers } else { $null })
            mySlot = $(if ($null -ne $status) { [string]$status.mySlot } else { $null })
            suite = $suiteInfo; suiteStatus = $suiteStatus; aggregateExit = $aggregateCode
            criteria = @($roleCriteria); writeReadOk = $writeReadOk; departure = $departure
            aggregateLog = @($aggregateLog | ForEach-Object { "$_" })
        }
    }
    } catch {
        if ($null -eq $windowFailure) { $windowFailure = 'INVALID(runner-collect-exception): ' + $_.Exception.Message }
        Write-Output ('COLLECT_FAILED ' + $_.Exception.Message)
    }
    # gob3e5 checkpoint: the two ends' floor-transition evidence belongs side by side in the receipt
    # (host stage was empty while the client stopped at ready-send-attempt; comparing them is the
    # difference between "mod never advanced" and "fixture never observed it").
    $rowA = @($results | Where-Object { $_.role -eq 'A' }) | Select-Object -First 1
    $rowB = @($results | Where-Object { $_.role -eq 'B' }) | Select-Object -First 1
    $depA = if ($null -ne $rowA) { $rowA.departure } else { $null }
    $depB = if ($null -ne $rowB) { $rowB.departure } else { $null }
    $floorTransition = [ordered]@{
        hostStage = $(if ($null -ne $depA) { [string]$depA.floorTransitionStage } else { $null })
        clientStage = $(if ($null -ne $depB) { [string]$depB.floorTransitionStage } else { $null })
        hostFingerprint = $(if ($null -ne $depA) { [string]$depA.floorFingerprint } else { $null })
        clientFingerprint = $(if ($null -ne $depB) { [string]$depB.floorFingerprint } else { $null })
        fingerprintsEqual = [bool]($null -ne $depA -and $null -ne $depB -and -not [string]::IsNullOrEmpty([string]$depA.floorFingerprint) -and ([string]$depA.floorFingerprint -eq [string]$depB.floorFingerprint))
        hostDeparted = $(if ($null -ne $depA) { [int]$depA.departedFoyer } else { 0 })
        clientDeparted = $(if ($null -ne $depB) { [int]$depB.departedFoyer } else { 0 })
        hostWaitFloorReady = $(if ($null -ne $depA) { [int]$depA.waitFloorReadySatisfied } else { 0 })
        clientWaitFloorReady = $(if ($null -ne $depB) { [int]$depB.waitFloorReadySatisfied } else { 0 })
        remoteSlotEntered = $(if ($null -ne $depB) { [int]$depB.remoteSlotEntered } else { 0 })
        hostLastStageAge = $(if ($null -ne $depA) { [string]$depA.lastStageAge } else { $null })
        clientLastStageAge = $(if ($null -ne $depB) { [string]$depB.lastStageAge } else { $null })
    }
    Write-Output ('FLOOR_TRANSITION hostStage=' + [string]$floorTransition.hostStage + ' clientStage=' + [string]$floorTransition.clientStage + ' fingerprintsEqual=' + $floorTransition.fingerprintsEqual + ' remoteSlotEntered=' + $floorTransition.remoteSlotEntered + ' hostLastStageAge=' + [string]$floorTransition.hostLastStageAge + ' clientLastStageAge=' + [string]$floorTransition.clientLastStageAge)
    $classification = if ($null -ne $windowFailure) { $windowFailure } elseif (@($results | Where-Object { $_.suiteStatus -ne 'SNAPSHOT_OBSERVED' }).Count -gt 0) { 'INVALID(suite-status)' } else { 'NATIVE_COMPLETED' }
    $windowResult = [ordered]@{
        schema = 1
        kind = 'room-snapshot-two-process-window'
        lane = '297-a3'
        issue = 297
        nativeWindowId = $NativeWindowId
        status = $classification
        launchStartUtc = $startedAt.ToUniversalTime().ToString('o')
        launchEndUtc = (Get-Date).ToUniversalTime().ToString('o')
        launchSeconds = [math]::Round(((Get-Date) - $startedAt).TotalSeconds, 2)
        timeoutSeconds = $TimeoutSeconds
        roles = $rolesList
        sessionPlan = $launchPlan['sessionPlan']
        candidateSha256 = $candidateSha
        deployedSha256 = $deployedSha
        fixtureSha256 = $fixtureSha
        externalMonitoringRecord = [ordered]@{ path = [IO.Path]::GetFullPath($ExternalMonitoringRecord); sha256 = (Get-FileSha256 $ExternalMonitoringRecord) }
        launches = @($launchRows)
        results = @($results)
        criteria = @($criteriaSummary)
        floorTransition = $floorTransition
        windowFailure = $windowFailure
        productAcceptance = $false
        diagLog = (Join-Path $run 'window-diag.log')
    }
    try {
        Write-JsonFile (Join-Path $run 'window-result.json') ([pscustomobject]$windowResult)
    } catch {
        Write-Output ('WINDOW_RESULT_WRITE_FAILED ' + $_.Exception.Message)
        throw
    }
    if ($null -ne $windowFailure) {
        $failureDoc = [ordered]@{
            schema = 1; lane = '297-a3'; issue = 297; nativeWindowId = $NativeWindowId
            status = $windowFailure; utc = (Get-Date).ToUniversalTime().ToString('o')
            timeoutSeconds = $TimeoutSeconds; windowSeconds = [math]::Round(((Get-Date) - $startedAt).TotalSeconds, 2)
            roles = $rolesList; launches = @($launchRows); results = @($results)
            diagLog = (Join-Path $run 'window-diag.log'); productAcceptance = $false
        }
        try { Write-JsonFile (Join-Path $run 'failure.json') ([pscustomobject]$failureDoc) }
        catch { Write-Output ('FAILURE_JSON_WRITE_FAILED ' + $_.Exception.Message) }
    }
    Write-Output ('WINDOW_RESULT status=' + $classification + ' out=' + $run)
    foreach ($rec in $roleRecords) { try { $rec.process.Dispose() } catch { } }
    if ($null -ne $windowFailure) { throw $windowFailure }
    if (@($results | Where-Object { $_.aggregateExit -ne 0 }).Count -gt 0) { throw 'One or more roles failed suite aggregation.' }
    return
}

if ($SanityLaunch) {
    if ([string]::IsNullOrEmpty($FixtureDll) -or -not (Test-Path -LiteralPath $FixtureDll)) {
        throw 'SanityLaunch requires -FixtureDll from a -CompileOnly run.'
    }
    $sanityId = if ([string]::IsNullOrEmpty($SanityRunId)) { 'sanity-' + (Get-Date -Format 'yyyyMMdd-HHmmss') } else { $SanityRunId }
    if ($sanityId -notmatch '^[A-Za-z0-9._-]+$') { throw 'SanityRunId must match [A-Za-z0-9._-]+.' }
    $fixtureSha = Get-FileSha256 $FixtureDll
    $deployedPath = Join-Path $game 'BepInEx/plugins/EtgMultiplayerMod.dll'
    $deployedSha = Get-FileSha256 $deployedPath
    $candidatePath = $deployedPath
    $candidateSha = $deployedSha
    $candidateSource = 'deployed'
    if (-not [string]::IsNullOrEmpty($CandidateManifest)) {
        if (-not (Test-Path -LiteralPath $CandidateManifest)) { throw ('Candidate manifest not found: ' + $CandidateManifest) }
        $manifest = Get-Content -LiteralPath $CandidateManifest -Raw | ConvertFrom-Json -Depth 40
        if ($manifest.ok -ne $true -or $manifest.drift -ne $false -or -not $manifest.retained.path) {
            throw 'Candidate manifest is not a retained, drift-free build receipt.'
        }
        $candidateSha = ([string]$manifest.retained.sha256).ToUpperInvariant()
        if ($candidateSha -notmatch '^[0-9A-F]{64}$') { throw 'Candidate manifest sha256 is invalid.' }
        if ((Get-FileSha256 $manifest.retained.path) -ne $candidateSha) { throw 'Candidate bytes differ from manifest.' }
        $candidatePath = [IO.Path]::GetFullPath([string]$manifest.retained.path)
        $candidateSource = 'manifest'
    }
    if ([string]::IsNullOrEmpty($candidateSha) -or $candidateSha -notmatch '^[0-9A-F]{64}$') {
        throw 'SanityLaunch needs a candidate DLL with a valid sha256 (deployed plugin or -CandidateManifest).'
    }
    $winhttpPath = Join-Path $game 'winhttp.dll'
    $doorstopPath = Join-Path $game 'doorstop_config.ini'
    $doorstopText = if (Test-Path -LiteralPath $doorstopPath) { Get-Content -LiteralPath $doorstopPath -Raw } else { '' }
    $targetAssembly = $null
    if ($doorstopText -match 'targetAssembly\s*=\s*([^\r\n]+)') { $targetAssembly = $Matches[1].Trim() }
    $loader = [ordered]@{
        schema = 1
        game = $game
        executable = (Join-Path $game 'EtG.exe')
        winhttp = [bool](Test-Path -LiteralPath $winhttpPath)
        doorstopConfig = [bool](Test-Path -LiteralPath $doorstopPath)
        doorstopEnabled = [bool]($doorstopText -match 'enabled\s*=\s*true')
        targetAssembly = $targetAssembly
    }
    $run = if (-not [string]::IsNullOrEmpty($OutputDirectory)) { [IO.Path]::GetFullPath($OutputDirectory) }
        else { Join-Path $project ('build/lane-297-a3/' + $sanityId) }
    $run = Assert-UnderProject $run
    $root = Join-Path $run 'root'
    $tree = Join-Path $root 'A'
    $identityPath = Join-Path $tree 'input-identity.json'
    $logPath = Join-Path $tree 'player.log'
    $arguments = New-LaunchArguments -Role 'A' -Tree $tree -Root $root -IdentityPath $identityPath -LogPath $logPath -Extra @('-etgm-snapshot-sanity', (Quote-Arg $sanityId))
    $treeLog = Join-Path $tree 'BepInEx/LogOutput.log'
    $markerPath = Join-Path $tree 'sanity-ready-A.json'
    $gameLog = Join-Path $game 'BepInEx/LogOutput.log'
    $plan = [ordered]@{
        schema = 1
        kind = 'sanity-launch-plan'
        issue = 297
        lane = '297-a3'
        sanityRunId = $sanityId
        fixtureDll = [IO.Path]::GetFullPath($FixtureDll)
        fixtureSha256 = $fixtureSha
        candidate = [ordered]@{ path = $candidatePath; sha256 = $candidateSha; source = $candidateSource }
        deployedPath = $deployedPath
        deployedSha256 = $deployedSha
        loader = $loader
        outputDirectory = $run
        tree = $tree
        workingDirectory = $tree
        argv = $arguments
        timeoutSeconds = $SanityTimeoutSeconds
        checksExpected = @('launch-chain', 'bepinex-root', 'fixture-ready', 'graceful-exit')
        productAcceptance = $false
        externalMonitoring = [ordered]@{ tool = 'none'; covered = $false; consequence = 'UNCOVERED(no-coverage)' }
        timestamp = (Get-Date).ToString('o')
    }
    if ($DryRun) {
        $plan['status'] = 'SANITY_DRY_RUN_NOT_LAUNCHED'
        $plan['outputDirectoryExists'] = [bool](Test-Path -LiteralPath $run)
        [pscustomobject]$plan | ConvertTo-Json -Depth 12
        return
    }
    if (-not ($loader.winhttp -and $loader.doorstopConfig -and $loader.doorstopEnabled)) {
        throw ('SanityLaunch aborted: game directory doorstop loader is not active: winhttp=' + $loader.winhttp + ' config=' + $loader.doorstopConfig + ' enabled=' + $loader.doorstopEnabled)
    }
    if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing EtG process detected; nothing stopped or launched.' }
    if (Test-Path -LiteralPath $run) { throw "OutputDirectory must be fresh: $run" }
    $null = New-Item -ItemType Directory -Path $run -Force
    $identityPath = New-RoleTree -Tree $tree -Role 'A' -Run $run -FixtureDll $FixtureDll -CandidatePath $candidatePath -CandidateSha $candidateSha -DeployedSha $deployedSha -FixtureSha $fixtureSha -LaunchId $sanityId
    $arguments = New-LaunchArguments -Role 'A' -Tree $tree -Root $root -IdentityPath $identityPath -LogPath $logPath -Extra @('-etgm-snapshot-sanity', (Quote-Arg $sanityId))
    $plan['argv'] = $arguments
    Write-JsonFile (Join-Path $run 'launch-argv.json') ([ordered]@{
        schema = 1
        kind = 'sanity-launch-argv'
        issue = 297
        lane = '297-a3'
        sanityRunId = $sanityId
        executable = $loader.executable
        workingDirectory = $tree
        argv = $arguments
        fixtureSha256 = $fixtureSha
        candidateSha256 = $candidateSha
        candidateSource = $candidateSource
        timestamp = (Get-Date).ToString('o')
    })
    $gameLogBefore = Get-FileSha256 $gameLog
    $gameProcess = Start-Process -FilePath $loader.executable -WorkingDirectory $tree -ArgumentList $arguments -PassThru -WindowStyle Hidden
    $started = Get-Date
    $deadline = $started.AddSeconds($SanityTimeoutSeconds)
    $chainSeen = $false
    $fixtureLoadingSeen = $false
    $chainSeenSeconds = $null
    $fixtureSeenSeconds = $null
    $marker = $null
    $markerSeenSeconds = $null
    $text = $null
    while ((Get-Date) -lt $deadline) {
        $text = Read-SharedText $treeLog
        if ($text) {
            if (-not $chainSeen -and $text -match 'Chainloader started') {
                $chainSeen = $true
                $chainSeenSeconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 2)
            }
            if (-not $fixtureLoadingSeen -and $text -match 'Loading \[Room Snapshot Fixture') {
                $fixtureLoadingSeen = $true
                $fixtureSeenSeconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 2)
            }
        }
        if ($null -eq $marker -and (Test-Path -LiteralPath $markerPath)) {
            try {
                $marker = Get-Content -LiteralPath $markerPath -Raw | ConvertFrom-Json -Depth 20
                $markerSeenSeconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 2)
            } catch { $marker = $null }
        }
        if ($gameProcess.HasExited) { break }
        Start-Sleep -Milliseconds 200
    }
    $closedWindow = $false
    if (-not $gameProcess.HasExited) {
        try { $closedWindow = $gameProcess.CloseMainWindow() } catch { $closedWindow = $false }
        $graceEnd = $started.AddSeconds([math]::Min($SanityTimeoutSeconds + 10, 115))
        while (-not $gameProcess.HasExited -and (Get-Date) -lt $graceEnd) { Start-Sleep -Milliseconds 200 }
    }
    $wallSeconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 2)
    $exitCode = $null
    $exited = $false
    if ($gameProcess.HasExited) {
        $exited = $true
        try { $gameProcess.WaitForExit() } catch { }
        $exitCode = $gameProcess.ExitCode
    }
    $processId = $gameProcess.Id
    $finalLog = Read-SharedText $treeLog
    if (-not $finalLog) { $finalLog = '' }
    $finalMarker = $null
    if (Test-Path -LiteralPath $markerPath) {
        try { $finalMarker = Get-Content -LiteralPath $markerPath -Raw | ConvertFrom-Json -Depth 20 } catch { $finalMarker = $null }
    }
    $gameLogAfter = Get-FileSha256 $gameLog
    $treeLogPathFull = [IO.Path]::GetFullPath($treeLog)
    $treeFull = [IO.Path]::GetFullPath($tree).TrimEnd([char]92)
    $bepRootExpected = Join-Path $tree 'BepInEx'
    $checks = @()
    $chainFinal = [bool]($finalLog -match 'Chainloader started')
    $fixtureFinal = [bool]($finalLog -match 'Loading \[Room Snapshot Fixture')
    $treeLogBytes = 0
    if (Test-Path -LiteralPath $treeLog) { $treeLogBytes = (Get-Item -LiteralPath $treeLog).Length }
    $checks += [ordered]@{
        id = 'launch-chain'
        passed = [bool]($chainFinal -and $fixtureFinal)
        detail = 'tree BepInEx log must contain "Chainloader started" and "Loading [Room Snapshot Fixture"'
        evidence = [ordered]@{
            log = $treeLogPathFull
            logExists = [bool](Test-Path -LiteralPath $treeLog)
            logBytes = $treeLogBytes
            logSha256 = (Get-FileSha256 $treeLog)
            chainloaderStarted = $chainFinal
            fixtureLoadingSeen = $fixtureFinal
            chainSeenSeconds = $chainSeenSeconds
            fixtureSeenSeconds = $fixtureSeenSeconds
            logTail = $(if ($finalLog) { @((@($finalLog -split "\r?\n")) | Select-Object -Last 20) } else { @() })
        }
    }
    $markerBepRoot = if ($null -ne $finalMarker) { [string]$finalMarker.bepInExRoot } else { $null }
    $rootMatch = $false
    if (-not [string]::IsNullOrEmpty($markerBepRoot)) {
        try {
            $rootMatch = ([IO.Path]::GetFullPath($markerBepRoot).TrimEnd([char]92) -ieq [IO.Path]::GetFullPath($bepRootExpected).TrimEnd([char]92))
        } catch { $rootMatch = $false }
    }
    $logInsideTree = $treeLogPathFull.StartsWith($treeFull + [char]92, [StringComparison]::OrdinalIgnoreCase)
    $gameLogUnchanged = ($gameLogBefore -eq $gameLogAfter)
    $checks += [ordered]@{
        id = 'bepinex-root'
        passed = [bool]($logInsideTree -and $rootMatch -and $gameLogUnchanged)
        detail = 'BepInEx log is written inside the tree, the fixture-reported BepInEx root equals <tree>/BepInEx, and the game directory LogOutput.log is unchanged'
        evidence = [ordered]@{
            treeLog = $treeLogPathFull
            logInsideTree = [bool]$logInsideTree
            expectedBepInExRoot = [IO.Path]::GetFullPath($bepRootExpected)
            fixtureReportedBepInExRoot = $markerBepRoot
            rootMatch = [bool]$rootMatch
            fixtureTreeGuard = 'fixture throws unless Paths.BepInExRootPath/.. equals <root>/A and generation-probe-owned.txt exists; the marker is only written after that guard'
            gameDirLog = $gameLog
            gameDirLogSha256Before = $gameLogBefore
            gameDirLogSha256After = $gameLogAfter
            gameDirLogUnchanged = [bool]$gameLogUnchanged
        }
    }
    $markerPidOk = ($null -ne $finalMarker -and [int]$finalMarker.pid -eq [int]$processId)
    $markerRunOk = ($null -ne $finalMarker -and [string]$finalMarker.suiteRunId -ceq $sanityId)
    $markerRoleOk = ($null -ne $finalMarker -and [string]$finalMarker.role -ceq 'A')
    $checks += [ordered]@{
        id = 'fixture-ready'
        passed = [bool]($null -ne $finalMarker -and $markerPidOk -and $markerRunOk -and $markerRoleOk)
        detail = 'fixture-written sanity-ready-A.json inside the tree carries suiteRunId/pid/role matching this launch'
        evidence = [ordered]@{
            marker = $markerPath
            markerExists = [bool](Test-Path -LiteralPath $markerPath)
            markerSha256 = (Get-FileSha256 $markerPath)
            markerSeenSeconds = $markerSeenSeconds
            suiteRunId = $(if ($null -ne $finalMarker) { [string]$finalMarker.suiteRunId } else { $null })
            expectedSuiteRunId = $sanityId
            pid = $(if ($null -ne $finalMarker) { $finalMarker.pid } else { $null })
            expectedPid = $processId
            role = $(if ($null -ne $finalMarker) { [string]$finalMarker.role } else { $null })
            status = $(if ($null -ne $finalMarker) { [string]$finalMarker.status } else { $null })
        }
    }
    $selfExitOk = [bool]($exited -and (-not $closedWindow) -and $null -ne $exitCode -and [int]$exitCode -eq 0 -and $wallSeconds -le $SanityTimeoutSeconds)
    $checks += [ordered]@{
        id = 'graceful-exit'
        passed = $selfExitOk
        detail = 'process exited by itself inside the timeout with exit code 0; CloseMainWindow was the only fallback and Kill is never used'
        evidence = [ordered]@{
            exited = [bool]$exited
            exitCode = $exitCode
            wallSeconds = $wallSeconds
            timeoutSeconds = $SanityTimeoutSeconds
            closeMainWindowRequested = [bool]$closedWindow
            selfExited = [bool]($exited -and -not $closedWindow)
            forcedKill = $false
        }
    }
    $failedChecks = @($checks | Where-Object { -not $_.passed } | ForEach-Object { $_.id })
    $sanityStatus = if ($failedChecks.Count -eq 0) { 'SANITY_PASS' } else { 'SANITY_FAIL(missing:' + ($failedChecks -join ',') + ')' }
    $sanityUncovered = @()
    if (-not ($chainFinal -and $fixtureFinal)) { $sanityUncovered += 'UNCOVERED(sanity-load-chain:see-checks.launch-chain)' }
    if (-not $selfExitOk) { $sanityUncovered += 'UNCOVERED(sanity-exit:see-checks.graceful-exit)' }
    $sanityResult = [ordered]@{
        schema = 1
        kind = 'sanity-launch'
        issue = 297
        lane = '297-a2'
        sanityRunId = $sanityId
        status = $sanityStatus
        checks = $checks
        process = [ordered]@{
            pid = $processId
            exited = [bool]$exited
            aliveAfterWindow = [bool](-not $exited)
            exitCode = $exitCode
            wallSeconds = $wallSeconds
            selfExited = [bool]($exited -and -not $closedWindow)
            closeMainWindowRequested = [bool]$closedWindow
            forcedKill = $false
        }
        launch = [ordered]@{
            executable = $loader.executable
            workingDirectory = $tree
            doorstopTarget = (Join-Path $tree 'BepInEx/core/BepInEx.Preloader.dll')
            argv = $arguments
            fixtureSha256 = $fixtureSha
            candidateSha256 = $candidateSha
            candidateSource = $candidateSource
            deployedSha256 = $deployedSha
            tree = $tree
            log = $treeLogPathFull
        }
        loader = $loader
        externalMonitoring = [ordered]@{ tool = 'none'; covered = $false; consequence = 'UNCOVERED(no-coverage)' }
        uncovered = $sanityUncovered
        productAcceptance = $false
        nativeUnityExecution = $true
        timestamp = (Get-Date).ToString('o')
    }
    Write-JsonFile (Join-Path $run 'sanity-result.json') $sanityResult
    Write-Output ('SANITY ' + $sanityStatus + ' checks=' + (($checks | ForEach-Object { $_.id + ':' + [string]$_.passed }) -join ',') + ' exit=' + $exitCode + ' seconds=' + $wallSeconds + ' out=' + $run)
    if ($failedChecks.Count -gt 0) {
        throw ('SanityLaunch failed: ' + $sanityStatus + ' (see ' + (Join-Path $run 'sanity-result.json') + ')')
    }
    return
}

throw 'Select a mode: -List, -ValidateOnly, -CompileOnly, -PlanOnly, -AggregateResult <path>, -AggregateSuite <path>, -LaunchGame or -SanityLaunch.'
