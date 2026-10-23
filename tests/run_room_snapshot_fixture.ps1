#requires -Version 7.0
# lane #297-a1 tests-only runner: room enemy snapshot / rewind / respawn fixture.
# Implemented on the #236-a1 skeleton. Self-written; no code/resource from
# ETG-Gameplay-Dashboard (GPL-3.0-only) is copied or loaded.
# Modes (exclusive): -List | -ValidateOnly | -CompileOnly | -PlanOnly |
#                    -AggregateResult <path> | -AggregateSuite <path> | -LaunchGame [-DryRun]
# This file never launches the game unless -LaunchGame is given together with a prometheus
# native window id, a retained candidate manifest and an external-monitoring record.
[CmdletBinding()]
param(
    [ValidateSet("room","boss")][string]$Mode = "room",
    [ValidateSet("snapshot","rewind","respawn","intro")][string]$Action = "snapshot",
    [string]$Actions,
    [ValidateRange(3,20)][int]$Repeat = 3,
    [ValidateSet("actor","observer")][string]$RoleMode = "actor",
    [ValidateSet("off","on","mid")][string]$SkipPath = "off",
    [ValidateRange(0,5)][int]$MidPhase = 2,
    [ValidateSet("A","B")][string]$Owner = "A",
    [ValidateSet("room","native")][string]$CameraView = "room",
    [ValidateRange(1,60)][single]$Seconds = 8,
    [ValidateRange(1,240)][int]$ObserveFrames = 30,
    [ValidateRange(1025,65533)][int]$BasePort = 19441,
    [ValidateRange(60,900)][int]$TimeoutSeconds = 300,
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

$modeCount = @($List, $ValidateOnly, $CompileOnly, $PlanOnly, $LaunchGame,
    [bool]$AggregateResult, [bool]$AggregateSuite).Where({ $_ }).Count
if ($modeCount -gt 1) {
    throw "Select one mode: List, ValidateOnly, CompileOnly, PlanOnly, AggregateResult, AggregateSuite, LaunchGame."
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
        lane = '297-a1'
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
        lane = '297-a1'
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
        else { Join-Path $project ("build/lane-297-a1/compile-" + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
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
        lane = '297-a1'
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
        else { Join-Path $project ("build/lane-297-a1/plan-" + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
    $run = Assert-UnderProject $run
    $null = New-Item -ItemType Directory -Path $run -Force
    $rolesList = @($Roles.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $perRoleSeconds = 5 * $cases.Count
    $estimatedWindowSeconds = 60 + $perRoleSeconds + 60
    $plan = [ordered]@{
        schema = 1
        lane = '297-a1'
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
    $aggregate = [ordered]@{
        schema = 1
        lane = '297-a1'
        issue = 297
        status = $(if ($analysisExit -eq 0) { 'SUITE_AGGREGATED' } else { 'SUITE_ANALYSIS_FAILED' })
        suiteResult = $path
        suiteResultSha256 = (Get-FileSha256 $path)
        suiteRunId = $suite.suiteRunId
        cases = $caseRows
        actions = $actionsList
        repeats = $Repeat
        analysis = [ordered]@{ exitCode = $analysisExit; output = $analysisPath; log = @($analysisLog | ForEach-Object { "$_" }) }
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
    $rolesList = @($Roles.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    if ($rolesList.Count -eq 0 -or @($rolesList | Where-Object { $_ -notin @('A','B') }).Count -gt 0) {
        throw 'Roles must be a subset of A,B.'
    }
    $run = if (-not [string]::IsNullOrEmpty($OutputDirectory)) { [IO.Path]::GetFullPath($OutputDirectory) }
        else { Join-Path $project ("build/lane-297-a1/window-" + $NativeWindowId + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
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
        lane = '297-a1'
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
    $owners = @()
    $launchRows = @()
    try {
        foreach ($role in $rolesList) {
            $tree = Join-Path $root $role
            $bep = Join-Path $tree 'BepInEx'
            $null = New-Item -ItemType Directory -Path (Join-Path $bep 'plugins'), (Join-Path $bep 'patchers'), (Join-Path $bep 'config') -Force
            Copy-Item -LiteralPath (Join-Path $game 'BepInEx/core') -Destination (Join-Path $bep 'core') -Recurse
            Copy-Item -LiteralPath $FixtureDll -Destination (Join-Path $bep 'plugins')
            Copy-Item -LiteralPath $manifest.retained.path -Destination (Join-Path $bep 'plugins/EtgMultiplayerMod.dll')
            $owned = Join-Path $tree 'generation-probe-owned.txt'
            [IO.File]::WriteAllText($owned, $run)
            $identity = [ordered]@{
                launchId = $NativeWindowId
                candidateSha256 = $candidateSha
                deployedSha256 = $deployedSha
                fixtureSha256 = $fixtureSha
            }
            $identityPath = Join-Path $tree 'input-identity.json'
            Write-JsonFile $identityPath $identity
            $logPath = Join-Path $tree 'player.log'
            $arguments = @('--doorstop-enable','true','--doorstop-target',(Join-Path $bep 'core/BepInEx.Preloader.dll'),
                '-windowed','-screen-width','960','-screen-height','540','-screen-fullscreen','0',
                '-etgm-snapshot-root', $root, '-etgm-tag', $role, '-etgm-snapshot-mode', $Mode,
                '-etgm-snapshot-actions', ($actionsList -join ','), '-etgm-snapshot-repeat', ([string]$Repeat),
                '-etgm-snapshot-role-mode', $RoleMode, '-etgm-snapshot-identity', $identityPath,
                '-etgm-snapshot-observe-frames', ([string]$ObserveFrames), '-logFile', $logPath)
            $process = Start-Process -FilePath (Join-Path $game 'EtG.exe') -WorkingDirectory $tree -ArgumentList $arguments -PassThru -WindowStyle Hidden
            $owners += [pscustomobject]@{ role = $role; process = $process; tree = $tree; started = $process.StartTime }
            $launchRows += [ordered]@{ role = $role; pid = $process.Id; started = $process.StartTime.ToString('o'); argv = $arguments; identity = $identityPath }
            if ($role -eq 'A' -and $rolesList -contains 'B') {
                $ready = Join-Path $tree 'fixture-ready-A.txt'
                $deadline = (Get-Date).AddSeconds(120)
                while (-not (Test-Path -LiteralPath $ready) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
                if (-not (Test-Path -LiteralPath $ready)) { throw 'A did not write fixture-ready-A.txt; B not launched.' }
            }
        }
        $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
        while (@($owners | Where-Object { -not $_.process.HasExited }).Count) {
            if ((Get-Date) -gt $deadline) { throw 'Room snapshot native run timed out.' }
            Start-Sleep -Milliseconds 500
        }
        $results = @()
        foreach ($ownerRow in $owners) {
            if ($ownerRow.process.ExitCode -ne 0) { throw ('Game exit code ' + $ownerRow.process.ExitCode + ': ' + $ownerRow.role) }
            $suitePath = Join-Path $ownerRow.tree 'suite-result.json'
            if (-not (Test-Path -LiteralPath $suitePath)) { throw ('Suite result missing: ' + $ownerRow.role) }
            $aggregateLog = @(& $PSCommandPath -AggregateSuite $suitePath -Python $Python -Repeat $Repeat -Actions ($actionsList -join ',') 2>&1)
            $aggregateCode = $LASTEXITCODE
            $results += [ordered]@{ role = $ownerRow.role; suiteResult = $suitePath; aggregateExit = $aggregateCode; log = @($aggregateLog | ForEach-Object { "$_" }) }
        }
        $launchPlan['status'] = 'NATIVE_LAUNCHED'
        $launchPlan['launches'] = $launchRows
        $launchPlan['results'] = $results
        Write-JsonFile (Join-Path $run 'run-result.json') $launchPlan
        Write-Output ('NATIVE_LAUNCHED roles=' + ($rolesList -join ',') + ' out=' + $run)
        if (@($results | Where-Object { $_.aggregateExit -ne 0 }).Count -gt 0) { throw 'One or more roles failed suite aggregation.' }
    } finally {
        foreach ($ownerRow in $owners) {
            try { if (-not $ownerRow.process.HasExited) { $ownerRow.process.Kill($true) } } catch { }
            $ownerRow.process.Dispose()
        }
    }
    return
}

throw 'Select a mode: -List, -ValidateOnly, -CompileOnly, -PlanOnly, -AggregateResult <path>, -AggregateSuite <path> or -LaunchGame.'
