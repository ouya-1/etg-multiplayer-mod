#requires -Version 7.0
# lane #236-a1 tests-only runner skeleton (coordinator-authored). Not executed in this order:
# no compile, no native, no deployment. Landing target: etgm-236-a1/tests/run_room_snapshot_fixture.ps1.
# Runtime-tree assembly and LaunchGame are intentionally unimplemented in the skeleton; see TODO markers.
# Self-written; no code/resource from ETG-Gameplay-Dashboard (GPL-3.0-only).
[CmdletBinding()]
param(
    [ValidateSet("room","boss")][string]$Mode = "room",
    [ValidateSet("snapshot","rewind","respawn","intro")][string]$Action = "snapshot",
    [ValidateRange(3,20)][int]$Repeat = 3,
    [ValidateSet("off","on","mid")][string]$SkipPath = "off",
    [ValidateRange(0,5)][int]$MidPhase = 2,
    [ValidateSet("A","B")][string]$Owner = "A",
    [ValidateSet("room","native")][string]$CameraView = "room",
    [ValidateRange(1,60)][single]$Seconds = 8,
    [ValidateRange(1025,65533)][int]$BasePort = 19341,
    [ValidateRange(60,900)][int]$TimeoutSeconds = 480,
    [string]$OutputDirectory,
    [string]$CandidateManifest,
    [string]$AggregateResult,
    [switch]$List,
    [switch]$ValidateOnly,
    [switch]$CompileOnly,
    [switch]$LaunchGame
)

$ErrorActionPreference = "Stop"
$project = Split-Path -Parent $PSScriptRoot
$modes = "snapshot","rewind","respawn","intro"
$selectedModes = @($List, $ValidateOnly, $CompileOnly, $LaunchGame, [bool]$AggregateResult).Where({ $_ })
if ($selectedModes.Count -gt 1) { throw "Select one mode: List, ValidateOnly, CompileOnly, LaunchGame or AggregateResult." }
if ($CameraView -cne "room") { throw "cameraView must be room for lane 236-a1 (Lead 2026-10-22 room-wide rule)." }
if ($Action -ne "intro" -and ($SkipPath -ne "off" -or $MidPhase -ne 2)) { throw "SkipPath/MidPhase are only valid with -Action intro." }
if ($Mode -eq "room" -and $Action -eq "intro") { throw "intro action is boss-side only (#298); use -Mode boss." }

function Get-FileSha256([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToUpperInvariant()
}

function Assert-UnderProject([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    $root = [IO.Path]::GetFullPath($project).TrimEnd([char]92) + [char]92
    if (-not $full.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Output path is outside the repository: $full"
    }
    return $full
}

function Get-DeployedDll {
    $game = Split-Path -Parent $project
    return Join-Path $game "BepInEx\plugins\EtgMultiplayerMod.dll"
}

function Read-CandidateIdentity {
    $result = [ordered]@{ provided = $false; manifestPath = $null; manifestSha256 = $null; candidateSha256 = $null }
    if ([string]::IsNullOrEmpty($CandidateManifest)) { return $result }
    $manifestPath = [IO.Path]::GetFullPath($CandidateManifest)
    if (-not (Test-Path -LiteralPath $manifestPath)) { throw "Candidate manifest not found: $manifestPath" }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json -Depth 20
    $sha = [string]$manifest.candidateSha256
    if ($sha -notmatch "^[0-9A-Fa-f]{64}$") { throw "Candidate manifest candidateSha256 is not a 64-hex value." }
    $result.provided = $true
    $result.manifestPath = $manifestPath
    $result.manifestSha256 = Get-FileSha256 $manifestPath
    $result.candidateSha256 = $sha.ToUpperInvariant()
    return $result
}

if ($List) {
    [pscustomobject]@{
        lane = "236-a1"
        fixture = "RealPlayRoomSnapshotFixture.cs"
        modes = $modes
        modeRoom = "standard room enemy snapshot/rewind/respawn (#297)"
        modeBoss = "boss-room decoration/intro snapshot (#298)"
        repeatMinimum = 3
        cameraView = "room"
        nativeUnityExecution = $false
    }
    return
}

if ($AggregateResult) {
    $path = [IO.Path]::GetFullPath($AggregateResult)
    if (-not (Test-Path -LiteralPath $path)) { throw "Result file not found: $path" }
    $receipt = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json -Depth 30
    $required = "schema","issue","runId","argv","candidateSha256","fixtureSha256","cameraView","nativeUnityExecution","productAcceptance","snapshots","diffs","uncovered"
    $missing = @($required | Where-Object { -not ($receipt.PSObject.Properties.Name -contains $_) })
    if ($missing.Count -gt 0) { throw ("Receipt missing fields: " + ($missing -join ",")) }
    if ([int]$receipt.schema -ne 1) { throw "Unsupported receipt schema." }
    if ([int]$receipt.issue -ne ($(if ($Mode -eq "boss") { 298 } else { 297 }))) { throw "Receipt issue does not match mode." }
    if ([string]$receipt.cameraView -cne "room") { throw "Receipt cameraView is not room." }
    if ([bool]$receipt.productAcceptance) { throw "Receipt must not claim product acceptance." }
    if ([string]$receipt.runId -notmatch "^[A-Za-z0-9._:-]+$") { throw "Receipt runId is not a stable identifier." }
    foreach ($snapshot in @($receipt.snapshots)) {
        if ([string]$snapshot.sha256 -notmatch "^[0-9A-Fa-f]{64}$") { throw "Snapshot sha256 is invalid." }
    }
    foreach ($control in @($receipt.negativeControls)) {
        if (-not [bool]$control.passed) { throw ("Negative control did not fail as expected: " + $control.name) }
    }
    [pscustomobject]@{
        status = "RECEIPT_VALIDATED"
        issue = $receipt.issue
        runId = $receipt.runId
        snapshots = @($receipt.snapshots).Count
        diffs = @($receipt.diffs).Count
        uncovered = @($receipt.uncovered).Count
        productAcceptance = $false
    }
    return
}

$candidate = Read-CandidateIdentity
$deployed = Get-DeployedDll
$deployedSha = Get-FileSha256 $deployed
if (-not [string]::IsNullOrEmpty($OutputDirectory) -and $ValidateOnly) {
    $null = Assert-UnderProject $OutputDirectory
}

if ($ValidateOnly) {
    [pscustomobject]@{
        status = "INPUT_VALIDATED_NOT_RUN"
        lane = "236-a1"
        mode = $Mode
        action = $Action
        repeat = $Repeat
        skipPath = $SkipPath
        midPhase = $MidPhase
        cameraView = $CameraView
        candidateSha256 = $candidate.candidateSha256
        candidateManifestSha256 = $candidate.manifestSha256
        deployedDll = $deployed
        deployedSha256 = $deployedSha
        nativeUnityExecution = $false
        productAcceptance = $false
    }
    return
}

if ($CompileOnly) {
    # The skeleton has no compile path. Compilation is gated: sisyphus compile slot, then
    # build_and_run.ps1 -BuildOnly in the worktree. This runner deliberately refuses instead of
    # silently compiling or launching.
    throw "COMPILE_ONLY_NOT_IMPLEMENTED_IN_SKELETON: use build_and_run.ps1 -BuildOnly after the sisyphus compile slot."
}

if ($LaunchGame) {
    # TODO(landing): build the fixture runtime tree (BepInEx x64 + fixture plugin + generation-probe-owned.txt),
    # set BasePort per role, start the game, wait for done.txt, then call -AggregateResult on result.json.
    # Not implemented in the skeleton so that no accidental native run can happen from this file.
    throw "LAUNCH_NOT_IMPLEMENTED_IN_SKELETON: native runs require sisyphus window + externalMonitoring PREREG."
}

$timestamp = Get-Date -Format "yyyyMMdd-HHmmss"
$root = if ([string]::IsNullOrEmpty($OutputDirectory)) {
    Join-Path $project ("local\room-snapshot-" + $Mode + "-" + $Action + "-" + $timestamp)
} else { [IO.Path]::GetFullPath($OutputDirectory) }
$root = Assert-UnderProject $root

[pscustomobject]@{
    status = "PLANNED_NOT_RUN"
    lane = "236-a1"
    mode = $Mode
    action = $Action
    repeat = $Repeat
    outputRoot = $root
    cleanup = "after each run: tools/prune_local.ps1 inventory, then approved prune for this output root only; record bytes before/after"
    compile = "gated (sisyphus compile slot -> build_and_run.ps1 -BuildOnly)"
    native = "gated (sisyphus window + externalMonitoring PREREG)"
    productAcceptance = $false
}

# TODO(landing) runner outline, to be implemented after momus independent review and compile gate:
# 1) copy/inspect the fixture runtime tree and refuse reparse-point paths;
# 2) write launch.json (argv, role, cameraView, repeat, skipPath, midPhase, runId, candidate/deployed SHA);
# 3) start game with -etgm-snapshot-root <root> -etgm-tag <Owner> ..., wait for done.txt or timeout;
# 4) aggregate result.json with -AggregateResult; require negativeControls all passed;
# 5) if done.txt is not SNAPSHOT_OBSERVED, classify INVALID(<done status>) without retry;
# 6) copy lightweight receipt to build/lane-236-a1/, then prune the runtime tree.
