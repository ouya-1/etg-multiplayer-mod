#requires -Version 7.0
# #298 Boss 房回卷/Intro/装饰恢复 夹具运行器（tests-only）。
# 模式：-List / -ValidateOnly / -CompileOnly / -LaunchGame / -Analyze / -SelfTest。
# 本 lane 只跑 -CompileOnly / -Analyze / -SelfTest；-LaunchGame 由 prometheus 在唯一 native 槽执行。
# 边界：不部署正式插件、不改存档、只管理本轮启动的进程；native 必需 user authorization + save protection waiver。
[CmdletBinding()]
param(
    [string]$Case = 'all',
    [ValidateRange(3,20)][int]$Repeats = 3,
    [ValidateSet('room')][string]$CameraView = 'room',
    [ValidateRange(1,65533)][int]$Seed = 17317,
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 900,
    [string]$OutputDirectory,
    [string]$CandidateManifest,
    [string]$DtoSource,
    [string]$NativeWindowId,
    [switch]$List,
    [switch]$ValidateOnly,
    [switch]$CompileOnly,
    [switch]$LaunchGame,
    [switch]$Analyze,
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$catalogPath = Join-Path $PSScriptRoot 'fixtures/boss-room-restore/cases.json'
$contractPath = Join-Path $PSScriptRoot 'fixtures/boss-room-restore/receipt-contract.json'
$fixtureSources = @('RealPlayBossRoomRestoreFixture.cs','RealPlayBossRoomRestoreObserve.cs')
$analyzer = Join-Path $PSScriptRoot 'analyze_boss_restore.py'
$expectedIssue = 298
$modes = @($List,$ValidateOnly,$CompileOnly,$LaunchGame,$Analyze,$SelfTest | Where-Object { $_ })
if ($modes.Count -gt 1) { throw 'Select exactly one mode: List, ValidateOnly, CompileOnly, LaunchGame, Analyze or SelfTest.' }
if ($modes.Count -eq 0) { $ValidateOnly = $true }
if (-not (Test-Path -LiteralPath $catalogPath)) { throw "Case catalog missing: $catalogPath" }
if (-not (Test-Path -LiteralPath $contractPath)) { throw "Receipt contract missing: $contractPath" }
$catalogHash = (Get-FileHash -LiteralPath $catalogPath -Algorithm SHA256).Hash
$contractHash = (Get-FileHash -LiteralPath $contractPath -Algorithm SHA256).Hash
$catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json -Depth 30
$contract = Get-Content -LiteralPath $contractPath -Raw | ConvertFrom-Json -Depth 30
if ((Get-FileHash -LiteralPath $catalogPath -Algorithm SHA256).Hash -cne $catalogHash) { throw 'Case catalog changed during admission.' }
if ($catalog.schema -ne 1 -or $catalog.issue -ne $expectedIssue) { throw 'Boss restore case catalog schema/issue invalid.' }
if ($contract.schema -ne 1 -or $contract.issue -ne $expectedIssue) { throw 'Boss restore receipt contract schema/issue invalid.' }
if ($catalog.cameraView -cne 'room' -or $CameraView -cne 'room') { throw 'Only cameraView=room is admitted (v1).' }
$caseIds = @($catalog.cases | ForEach-Object id)
if ($Case -cne 'all') {
    foreach ($wanted in ($Case -split ',')) {
        if ($wanted.Trim() -cnotin $caseIds) { throw "Unknown boss restore case: $($wanted.Trim())" }
    }
}
if ($Repeats -lt [int]$catalog.minRepeats) { throw "Repeats must be >= $($catalog.minRepeats)." }
foreach ($caseRow in $catalog.cases) {
    if ($caseRow.skipPath -cnotin @($contract.introPaths)) { throw "Case $($caseRow.id) skipPath not admitted." }
    if ([int]$caseRow.repeats -lt [int]$contract.minRepeats) { throw "Case $($caseRow.id) repeats < minRepeats." }
}

function Write-BossRestoreJson([string]$Path, $Value) {
    $Value | ConvertTo-Json -Depth 40 | Set-Content -LiteralPath $Path -Encoding utf8NoBOM
}
function Get-BossRestoreHash([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Assert-BossRestorePath([string]$Path, [string]$Root) {
    $full = [IO.Path]::GetFullPath($Path)
    $prefix = [IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    if (-not $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw "Path is outside its output root: $full" }
    $current = $full
    while ($current) {
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -LiteralPath $current -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse path: $current" }
        }
        $current = [IO.Path]::GetDirectoryName($current)
    }
    return $full
}

if ($List) {
    $catalog.cases | Select-Object id, skipPath, midPhase, repeats
    return
}

if ($SelfTest) {
    & python $analyzer --self-test --contract $contractPath --cases $catalogPath
    if ($LASTEXITCODE -ne 0) { throw "Analyzer self-test failed: $LASTEXITCODE" }
    return
}

$build = Join-Path $project 'build'
$runId = [guid]::NewGuid().ToString('N')
if (-not $NativeWindowId) { $NativeWindowId = 'window-' + $runId.Substring(0, 8) }
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $build ('boss-restore-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $runId.Substring(0,8)) }
$run = Assert-BossRestorePath $run $build
if (-not $Analyze -and (Test-Path -LiteralPath $run)) { throw 'OutputDirectory must be a fresh build child.' }
if ($Analyze -and -not (Test-Path -LiteralPath $run)) { throw "Analyze root missing: $run" }

$dtoPath = $null
$dtoSha = $null
$candidatePath = $null
$candidateSha = $null
$deployedSha = $null
$fixtureSha = ''
$dtoCandidates = @()
if ($DtoSource) { $dtoCandidates += $DtoSource } else {
    $dtoCandidates += (Join-Path $PSScriptRoot 'RoomSnapshotReceipt.cs')
    $dtoCandidates += (Join-Path (Split-Path -Parent $game) 'etgm-297-a1/tests/RoomSnapshotReceipt.cs')
    $dtoCandidates += (Join-Path $project '.claude/worktrees/297-a1/tests/RoomSnapshotReceipt.cs')
}
foreach ($candidate in $dtoCandidates) {
    if ($candidate -and (Test-Path -LiteralPath $candidate)) { $dtoPath = [IO.Path]::GetFullPath($candidate); break }
}
if ($dtoPath) { $dtoSha = Get-BossRestoreHash $dtoPath }

$deployedPlugin = Join-Path $game 'BepInEx/plugins/EtgMultiplayerMod.dll'
if (Test-Path -LiteralPath $deployedPlugin) { $deployedSha = Get-BossRestoreHash $deployedPlugin }

if ($CandidateManifest) {
    $manifest = Get-Content -LiteralPath $CandidateManifest -Raw | ConvertFrom-Json -Depth 40
    if ($manifest.ok -ne $true -or $manifest.drift -ne $false -or $manifest.mode -cne 'PrivateCompile' -or $manifest.synthetic.mirror -or $manifest.retained.state -cne 'RETAINED' -or -not $manifest.retained.path) {
        throw 'Native execution requires a successful nonsynthetic build_review_candidate -RetainCandidate receipt.'
    }
    $candidatePath = [IO.Path]::GetFullPath($manifest.retained.path)
    $null = Assert-BossRestorePath $candidatePath $project
    $candidateSha = Get-BossRestoreHash $candidatePath
    if ($candidateSha -cne $manifest.retained.sha256 -or $manifest.retained.sha256 -cne $manifest.candidate.sha256) { throw 'Candidate bytes differ from the build receipt.' }
}

$sourceIdentity = [Collections.Generic.List[object]]::new()
foreach ($name in $fixtureSources) {
    $path = Join-Path $PSScriptRoot $name
    if (-not (Test-Path -LiteralPath $path)) { throw "Fixture source missing: $name" }
    $sourceIdentity.Add([ordered]@{path=$path; sha256=(Get-BossRestoreHash $path); kind='fixture-source'})
}
$sourceIdentity.Add([ordered]@{path=$catalogPath; sha256=$catalogHash; kind='catalog'})
$sourceIdentity.Add([ordered]@{path=$contractPath; sha256=$contractHash; kind='contract'})
$sourceIdentity.Add([ordered]@{path=$analyzer; sha256=(Get-BossRestoreHash $analyzer); kind='analyzer'})
$sourceIdentity.Add([ordered]@{path=$PSCommandPath; sha256=(Get-BossRestoreHash $PSCommandPath); kind='runner'})
if ($dtoPath) { $sourceIdentity.Add([ordered]@{path=$dtoPath; sha256=$dtoSha; kind='shared-dto-readonly'}) }

if ($ValidateOnly) {
    [pscustomobject]@{
        status = $(if ($dtoPath) { 'INPUT_VALIDATED_NOT_COMPILED' } else { 'INPUT_VALIDATED_DTO_MISSING' })
        issue = $expectedIssue; cases = $caseIds; repeats = $Repeats; cameraView = $CameraView
        dtoPath = $dtoPath; dtoSha256 = $dtoSha; deployedSha256 = $deployedSha; candidateSha256 = $candidateSha
        catalogSha256 = $catalogHash; contractSha256 = $contractHash
        nativeUnityExecution = $false; productAcceptance = $false
    }
    return
}

function Compile-BossRestoreFixture([string]$Root) {
    $inputs = Join-Path $Root 'inputs'
    $compiled = Join-Path $Root 'compiled'
    $null = New-Item -ItemType Directory -Path $inputs,$compiled -Force
    foreach ($name in $fixtureSources) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $inputs $name) }
    Copy-Item -LiteralPath $dtoPath -Destination (Join-Path $inputs 'RoomSnapshotReceipt.cs')
    if ((Get-BossRestoreHash (Join-Path $inputs 'RoomSnapshotReceipt.cs')) -cne $dtoSha) { throw 'DTO freeze changed during copy.' }
    $managed = Join-Path $game 'EtG_Data/Managed'
    $references = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
        'Assembly-CSharp-firstpass.dll','PlayMaker.dll','UnityEngine.dll','UnityEngine.CoreModule.dll',
        'UnityEngine.PhysicsModule.dll','UnityEngine.Physics2DModule.dll','UnityEngine.AnimationModule.dll',
        'UnityEngine.ParticleSystemModule.dll','UnityEngine.JSONSerializeModule.dll',
        'UnityEngine.ScreenCaptureModule.dll') | ForEach-Object { Join-Path $managed $_ }
    $references += @((Join-Path $game 'BepInEx/core/BepInEx.dll'),(Join-Path $game 'BepInEx/core/0Harmony.dll'))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $fixtureDll = Join-Path $compiled 'BossRoomRestoreFixture.dll'
    $compileArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5','-target:library',"-out:$fixtureDll")
    $compileArgs += @('RealPlayBossRoomRestoreFixture.cs','RealPlayBossRoomRestoreObserve.cs','RoomSnapshotReceipt.cs') | ForEach-Object { Join-Path $inputs $_ }
    $compileArgs += $references | ForEach-Object { "-r:$_" }
    $compileLog = @(& $compiler @compileArgs 2>&1)
    $compileExit = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $Root 'compile.log') -Encoding utf8NoBOM
    $fixtureHash = if (Test-Path -LiteralPath $fixtureDll) { Get-BossRestoreHash $fixtureDll } else { '' }
    $script:fixtureSha = $fixtureHash
    Write-BossRestoreJson (Join-Path $Root 'compile-result.json') ([ordered]@{
        schema=1; issue=$expectedIssue; status=$(if ($compileExit -eq 0) { 'COMPILED_NOT_RUN' } else { 'COMPILE_FAILED' })
        exitCode=$compileExit; compiler=$compiler; dtoPath=$dtoPath; dtoSha256=$dtoSha
        fixturePath=$fixtureDll; fixtureSha256=$fixtureHash; sources=@($sourceIdentity.ToArray())
        log=(Join-Path $Root 'compile.log'); nativeUnityExecution=$false; productAcceptance=$false
    })
    if ($compileExit -ne 0) { throw ('Boss restore fixture compile failed: ' + ($compileLog -join [Environment]::NewLine)) }
    return $fixtureDll
}

if ($CompileOnly) {
    if (-not $dtoPath) { throw 'COMPILE-BLOCKED(dto-missing): shared DTO tests/RoomSnapshotReceipt.cs not found; pass -DtoSource.' }
    $null = New-Item -ItemType Directory -Path $run -Force
    $null = Compile-BossRestoreFixture $run
    Write-Output "COMPILE-DONE exit=0 $run"
    return
}

if ($Analyze) {
    $analysisPath = Join-Path $run 'analysis.json'
    & python $analyzer --root $run --contract $contractPath --cases $catalogPath --out $analysisPath
    $analyzeExit = $LASTEXITCODE
    Write-Output "ANALYZE exit=$analyzeExit analysis=$analysisPath"
    if ($analyzeExit -ne 0) { throw "Analyzer reported violations: $analysisPath" }
    return
}

# -LaunchGame ---------------------------------------------------------------
if (-not $CandidateManifest) { throw 'LaunchGame requires -CandidateManifest from tools/build_review_candidate.ps1 -RetainCandidate.' }
if (-not $dtoPath) { throw 'COMPILE-BLOCKED(dto-missing): shared DTO tests/RoomSnapshotReceipt.cs not found; pass -DtoSource.' }
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing EtG detected; nothing stopped or launched.' }
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
Assert-ProbeLaunchMode -LaunchRequested $true -UserAuthorizedLive $true -SaveProtectionWaived $true

$status = 'NOT_STARTED'
$failure = ''
$cleanupFailures = [Collections.Generic.List[string]]::new()
$owners = [Collections.Generic.List[object]]::new()
$launched = $false
$saveBefore = $null
$formal = Join-Path $env:USERPROFILE 'AppData/LocalLow/Dodge Roll/Enter the Gungeon'
try {
    $null = New-Item -ItemType Directory -Path $run
    $fixtureDll = Compile-BossRestoreFixture $run
    $inputs = Join-Path $run 'inputs'
    $compiled = Join-Path $run 'compiled'
    foreach ($name in @('ProbeSaveIsolationPatcher.cs','ProbePlatformIsolationPatcher.cs','ProbePlatformPolicy.cs')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $inputs $name)
    }
    $managed = Join-Path $game 'EtG_Data/Managed'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $patcher = Join-Path $compiled 'ProbeEarlyIsolation.dll'
    $patcherArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5','-target:library',"-out:$patcher","-r:$managed/mscorlib.dll","-r:$managed/System.dll","-r:$managed/System.Core.dll","-r:$game/BepInEx/core/Mono.Cecil.dll")
    $patcherArgs += @('ProbeSaveIsolationPatcher.cs','ProbePlatformIsolationPatcher.cs','ProbePlatformPolicy.cs') | ForEach-Object { Join-Path $inputs $_ }
    $patcherLog = @(& $compiler @patcherArgs 2>&1)
    $patcherExit = $LASTEXITCODE
    $patcherLog | Set-Content -LiteralPath (Join-Path $run 'patcher-compile.log') -Encoding utf8NoBOM
    if ($patcherExit -ne 0) { throw ('Save isolation patcher compile failed: ' + ($patcherLog -join [Environment]::NewLine)) }
    $frozenCandidate = Join-Path $inputs 'EtgMultiplayerMod.dll'
    Copy-Item -LiteralPath $candidatePath -Destination $frozenCandidate
    if ((Get-BossRestoreHash $frozenCandidate) -cne $candidateSha) { throw 'Candidate freeze changed.' }
    $formalFiles = @()
    foreach ($relative in @('EtG.exe','steam_appid.txt','doorstop_config.ini','BepInEx/plugins/EtgMultiplayerMod.dll','BepInEx/config/com.local.etg.multiplayer.cfg')) {
        $path = Join-Path $game $relative
        $formalFiles += [ordered]@{path=$path; sha256=(Get-BossRestoreHash $path)}
    }
    Write-BossRestoreJson (Join-Path $run 'formal-files-before.json') $formalFiles
    $saveBefore = @(Get-ProbeSaveSnapshot -Directory $formal)
    $backup = Join-Path $run 'formal-save-backup'
    $null = New-Item -ItemType Directory -Path $backup
    Copy-ProbeFullSaveBackup -Directory $formal -Before $saveBefore -Destination $backup
    $runtime = Join-Path $run 'A'
    $bep = Join-Path $runtime 'BepInEx'
    $null = New-Item -ItemType Directory -Path "$bep/plugins","$bep/patchers","$bep/config","$runtime/save","$run/suites"
    Copy-Item -LiteralPath "$game/BepInEx/core" -Destination "$bep/core" -Recurse
    Copy-Item -LiteralPath $fixtureDll,$frozenCandidate -Destination "$bep/plugins"
    Copy-Item -LiteralPath $patcher -Destination "$bep/patchers"
    [IO.File]::WriteAllText((Join-Path $runtime 'generation-probe-owned.txt'), $run)
    [IO.File]::WriteAllText("$bep/config/com.local.etg.multiplayer.cfg", '[Network]' + [Environment]::NewLine)
    [IO.File]::WriteAllText((Join-Path $runtime 'candidate.sha256'), $candidateSha + [Environment]::NewLine)
    [IO.File]::WriteAllText((Join-Path $runtime 'deployed.sha256'), $deployedSha + [Environment]::NewLine)
    $exe = Join-Path $game 'EtG.exe'
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $launchCases = if ($Case -eq 'all') { @($caseIds) } else { @($Case -split ',' | ForEach-Object { $_.Trim() }) }
    $launches = [Collections.Generic.List[object]]::new()
    foreach ($launchCase in $launchCases) {
        if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Unowned game appeared; no further process launched.' }
        foreach ($stale in @('done.txt','fixture-error.txt','suite-result.json')) {
            $stalePath = Join-Path $runtime $stale
            if (Test-Path -LiteralPath $stalePath) { Remove-Item -LiteralPath $stalePath -Force }
        }
        Write-BossRestoreJson (Join-Path $runtime 'request.json') ([ordered]@{
            schema=1; suiteRunId=$runId; nativeWindowId=$NativeWindowId; caseFilter=$launchCase; repeats=$Repeats; cameraView=$CameraView
            seed=$Seed; floorScene=$catalog.floorScene; timeoutSeconds=$TimeoutSeconds; mode='single'
            candidateSha256=$candidateSha; deployedSha256=$deployedSha
        })
        $arguments = @('--doorstop-enable','true','--doorstop-target',('"' + "$bep/core/BepInEx.Preloader.dll" + '"'),
            '-windowed','-screen-width','1280','-screen-height','720','-screen-fullscreen','0',
            '-etgm-boss-root',('"' + $run + '"'),'-etgm-tag','A','-etgm-camera-view',$CameraView,
            '-etgm-boss-cases',('"' + $catalogPath + '"'),'-etgm-boss-case',$launchCase,
            '-etgm-boss-repeats',$Repeats,'-etgm-boss-seed',$Seed,'-etgm-boss-timeout',$TimeoutSeconds,
            '-etgm-boss-suite',($runId + '-' + $launchCase),
            '-logFile',('"' + "$runtime/player.log" + '"'))
        $process = Start-Process -FilePath $exe -WorkingDirectory $runtime -ArgumentList $arguments -WindowStyle Hidden -PassThru
        $owners.Add([pscustomobject]@{role=('A-' + $launchCase); process=$process; pid=$process.Id; start=$process.StartTime; runtime=$runtime; executable=$exe})
        $launched = $true
        $launchRecord = [ordered]@{
            caseId=$launchCase; nativeWindowId=$NativeWindowId; pid=$process.Id; started=$process.StartTime.ToString('o');
            executable=$exe; arguments=$arguments; suiteRunId=($runId + '-' + $launchCase)
            candidateSha256=$candidateSha; fixtureSha256=$fixtureSha; dtoSha256=$dtoSha
        }
        $launches.Add($launchRecord)
        while (-not $process.HasExited) {
            if ((Get-Date) -gt $deadline) { throw 'INVALID(harness-truncated): native window exceeded its time budget.' }
            if (Test-Path -LiteralPath (Join-Path $runtime 'fixture-error.txt')) {
                throw ('Native fixture failed (' + $launchCase + '): ' + (Get-Content -LiteralPath (Join-Path $runtime 'fixture-error.txt') -Raw).Trim())
            }
            Start-Sleep -Milliseconds 500
        }
        $process.Refresh()
        if ($process.ExitCode -ne 0) { throw "Game exit code $($process.ExitCode) on launch $launchCase." }
        $donePath = Join-Path $runtime 'done.txt'
        if (-not (Test-Path -LiteralPath $donePath)) { throw "Launch $launchCase ended without done.txt." }
        $done = (Get-Content -LiteralPath $donePath -Raw).Trim()
        if ($done -notlike 'SNAPSHOT_OBSERVED*') { throw "Launch $launchCase status: $done" }
        $suitePath = Join-Path $runtime 'suite-result.json'
        if (-not (Test-Path -LiteralPath $suitePath)) { throw "Launch $launchCase wrote no suite-result.json." }
        Copy-Item -LiteralPath $suitePath -Destination (Join-Path $run ('suites/' + $launchCase + '.json')) -Force
        Start-Sleep -Milliseconds 200
    }
    Write-BossRestoreJson (Join-Path $run 'launches.json') @($launches.ToArray())
    $analysisPath = Join-Path $run 'analysis.json'
    & python $analyzer --root $run --contract $contractPath --cases $catalogPath --out $analysisPath
    $analyzeExit = $LASTEXITCODE
    if ($analyzeExit -ne 0) { throw "Analyzer reported violations: $analysisPath" }
    $status = 'OBSERVED_REVIEW_REQUIRED'
} catch {
    $status = 'FIXTURE_ERROR'
    $failure = $_.Exception.Message
} finally {
    foreach ($ownerRecord in $owners) {
        $errorText = Stop-ProbeOwnedProcess -Process $ownerRecord.process -StartedAt $ownerRecord.start -Executable $ownerRecord.executable
        if ($errorText) { $cleanupFailures.Add("$($ownerRecord.role): $errorText") }
    }
    if ($saveBefore) {
        $audit = Get-ProbeSaveAudit -Directory $formal -Before $saveBefore -ExcludeRelative @('Analytics') -ExcludedReason 'unity-analytics-non-save'
        Write-BossRestoreJson (Join-Path $run 'save-after-audit.json') $audit
        if ($audit.failures.Count) { $cleanupFailures.Add('Formal save audit changed; backup retained, no automatic restore.') }
    }
    foreach ($ownerRecord in $owners) {
        $runtime = $ownerRecord.runtime
        foreach ($relative in @('BepInEx','save')) {
            $target = Join-Path $runtime $relative
            if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force -ErrorAction SilentlyContinue }
        }
    }
    Write-BossRestoreJson (Join-Path $run 'run-result.json') ([ordered]@{
        schema=1; issue=$expectedIssue; status=$status; error=$failure; suiteRunId=$runId; nativeWindowId=$NativeWindowId
        caseFilter=$Case; repeats=$Repeats; cameraView=$CameraView; seed=$Seed
        candidateSha256=$candidateSha; deployedSha256=$deployedSha; dtoSha256=$dtoSha
        fixtureSha256=$fixtureSha; nativeUnityExecution=$launched; productAcceptance=$false
        timeoutSeconds=$TimeoutSeconds; startedAt=(Get-Date).ToString('o')
        cleanup=$(if ($cleanupFailures.Count) { 'BLOCKED' } else { 'CLEANED' })
        cleanupFailures=@($cleanupFailures.ToArray())
    })
    Write-Output "$status $run"
}
if ($status -eq 'FIXTURE_ERROR' -or $cleanupFailures.Count) {
    throw ('Boss restore fixture incomplete: ' + $failure + ' ' + ($cleanupFailures -join '; '))
}
