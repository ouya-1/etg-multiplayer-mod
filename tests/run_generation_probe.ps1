param(
    [ValidateRange(30,600)][int]$TimeoutSeconds = 300,
    [ValidateSet('all','native','empty-flags','yield-noise','isolated-noise','uniform-inputs')][string]$Mode = 'native',
    [string]$Seed = '892748981',
    [string]$Floor = '1',
    [string]$Pairs = '',
    [string]$SaveMode = 'fresh',
    [string]$HostSaveDirectory,
    [string]$ClientSaveDirectory,
    [switch]$FreshSave,
    [switch]$ReportedIssues,
    [switch]$LiveInput,
    [switch]$StartupOnly,
    [switch]$UserAuthorizedLive,
    [switch]$SaveProtectionWaived,
    [switch]$LaunchGame,
    [switch]$OfflineSelfCheck,
    [switch]$SelfTest,
    [switch]$SelfTestWrongGuid
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
$seeds = @($Seed -split ',' | ForEach-Object { [int]$_.Trim() } | Where-Object { $_ -gt 0 } | Sort-Object -Unique)
$floors = @($Floor -split ',' | ForEach-Object { [int]$_.Trim() } | Where-Object { $_ -ge 1 -and $_ -le 5 } | Sort-Object -Unique)
$pairList = [Collections.Generic.List[object]]::new()
if (-not [string]::IsNullOrWhiteSpace($Pairs)) {
    foreach ($pairText in ($Pairs -split ',')) {
        $m = [regex]::Match($pairText.Trim(), '^(\d+):(\d+)$')
        if (-not $m.Success) { throw ("INVALID(pairs:entry) '" + $pairText + "'; expected floor:seed.") }
        $pf = [int]$m.Groups[1].Value; $ps = [int]$m.Groups[2].Value
        if ($pf -lt 1 -or $pf -gt 5 -or $ps -le 0) { throw ("INVALID(pairs:range) '" + $pairText + "'.") }
        if (@($pairList | Where-Object { $_.floor -eq $pf -and $_.seed -eq $ps }).Count -gt 0) {
            throw ("INVALID(pairs:duplicate) '" + $pf + ':' + $ps + "'.")
        }
        $pairList.Add([pscustomobject]@{ floor=$pf; seed=$ps })
    }
}
if ($pairList.Count -eq 0 -and $seeds.Count -eq 0) { throw 'Seed must contain at least one positive value.' }
if ($pairList.Count -eq 0 -and $floors.Count -eq 0) { throw 'Floor must contain at least one value in 1..5.' }
if ($LaunchGame -and -not $StartupOnly) {
    if (-not ($UserAuthorizedLive -and $SaveProtectionWaived -and $HostSaveDirectory -and $ClientSaveDirectory)) {
        throw 'Live seed scan requires explicit -UserAuthorizedLive -SaveProtectionWaived -HostSaveDirectory -ClientSaveDirectory; fail-closed.'
    }
}
if ($OfflineSelfCheck) {
    if (-not $LaunchGame) { throw 'OfflineSelfCheck requires -LaunchGame to prove the live guard.' }
    foreach ($pair in @(@('HostSaveDirectory',$HostSaveDirectory), @('ClientSaveDirectory',$ClientSaveDirectory))) {
        $resolved = (Resolve-Path -LiteralPath $pair[1]).Path
        if (-not (Test-Path -LiteralPath (Join-Path $resolved 'SlotA.save') -PathType Leaf)) {
            throw ($pair[0] + ' must contain SlotA.save.')
        }
    }
    Write-Output 'PASS offline fail-closed: LaunchGame+UserAuthorizedLive+SaveProtectionWaived+HostSaveDirectory+ClientSaveDirectory; reached pre-launch boundary.'
    return
}
Assert-ProbeNativeStorageLaunch -LaunchRequested ([bool]$LaunchGame) -StorageIsolationWaived:([bool]$SaveProtectionWaived)
if ($LiveInput -and (-not $ReportedIssues -or -not $LaunchGame)) {
    throw 'LiveInput requires ReportedIssues and an explicit LaunchGame.'
}
if ($StartupOnly -and $ReportedIssues) { throw 'StartupOnly does not load the product plugin.' }
if ($LaunchGame -and -not $StartupOnly -and -not $ReportedIssues -and ($Mode -eq 'all' -or ($seeds.Count -eq 0 -and $pairList.Count -eq 0))) {
    throw 'Controlled generation requires one explicit mode and positive seeds.'
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) {
    throw 'Existing game detected; nothing was stopped or launched.'
}
$mutex = New-Object Threading.Mutex($false, 'Local\EtgmGenerationProbe')
$ownedMutex = $false
$process = $null
$ownedStartTime = $null
$executable = $null
$saveHashes = @()
$saveSnapshot = @()
$saveSnapshotTaken = $false
$saveAudit = $null
$formalSave = $null
$failure = ''
$timedOut = $false
$unresponsive = $false
$osFault = $false
$faultCheckCompleted = $false
$processExited = $false
$exitCode = $null
$doneText = ''
$run = $null
try {
try { $ownedMutex = $mutex.WaitOne(0) }
catch [Threading.AbandonedMutexException] { $ownedMutex = $true }
if (-not $ownedMutex) { throw 'Another probe owns the runner; parallel game starts are disabled.' }
$project = Split-Path -Parent $PSScriptRoot
$game = $project
while ((-not ((Test-Path -LiteralPath (Join-Path $game 'EtG.exe') -PathType Leaf) -and (Test-Path -LiteralPath (Join-Path $game 'EtG_Data\Managed') -PathType Container))) -or ($game -match '[\\/]\.claude[\\/]worktrees([\\/]|$)')) {
    $parent = Split-Path -Parent $game
    if (-not $parent -or $parent -eq $game) { throw 'EtG.exe not found above project root.' }
    $game = $parent
}
$executable = (Resolve-Path -LiteralPath (Join-Path $game 'EtG.exe')).Path
$run = Join-Path $project ('build\generation-probe-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
$null = New-Item -ItemType Directory -Path $run
$runtime = Join-Path $run 'runtime'
$bep = Join-Path $runtime 'BepInEx'
$null = New-Item -ItemType Directory -Path $bep
foreach ($name in @('core')) {
    Copy-Item -LiteralPath (Join-Path $game "BepInEx\$name") -Destination (Join-Path $bep $name) -Recurse
}
$null = New-Item -ItemType Directory -Path (Join-Path $bep 'plugins'),(Join-Path $bep 'patchers'),(Join-Path $runtime 'save')
$formalSave = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$hostSave = $null; $clientSave = $null
if ($HostSaveDirectory) {
    $hostSave = (Resolve-Path -LiteralPath $HostSaveDirectory).Path
    if (-not (Test-Path -LiteralPath (Join-Path $hostSave 'SlotA.save') -PathType Leaf)) { throw 'HostSaveDirectory must contain SlotA.save.' }
}
if ($ClientSaveDirectory) {
    $clientSave = (Resolve-Path -LiteralPath $ClientSaveDirectory).Path
    if (-not (Test-Path -LiteralPath (Join-Path $clientSave 'SlotA.save') -PathType Leaf)) { throw 'ClientSaveDirectory must contain SlotA.save.' }
}
# Audit the entire persistent tree; only root Slot files are gameplay inputs.
$saveExcludes = @('Crashes','Unity','output_log.txt','steam_autocloud.vdf')
$saveSnapshot = @(Get-ProbeSaveSnapshot -Directory $formalSave -ExcludeRelative $saveExcludes)
$saveSnapshotTaken = $true
$saveHashes = @(Get-ChildItem -LiteralPath $formalSave -Filter 'Slot*' -File |
    ForEach-Object { Get-FileHash -LiteralPath $_.FullName })
$isolatedSource = if ($hostSave) { $hostSave } else { $formalSave }
foreach ($file in Get-ChildItem -LiteralPath $isolatedSource -Filter 'Slot*' -File) {
    if ($FreshSave) { continue }
    Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $runtime 'save')
}
$isolatedSaveHashes = @(Get-ChildItem -LiteralPath (Join-Path $runtime 'save') -File -ErrorAction SilentlyContinue |
    ForEach-Object { Get-FileHash -LiteralPath $_.FullName })
[IO.File]::WriteAllText((Join-Path $runtime 'generation-probe-owned.txt'), $run)
$guardText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'TestDesktopGuard.cs'))
$guardText = $guardText.Substring(0, $guardText.IndexOf('public sealed partial class FourPlayerScenario'))
$guard = Join-Path $run 'TestDesktopGuard.cs'
[IO.File]::WriteAllText($guard, $guardText)
$managed = Join-Path $game 'EtG_Data\Managed'
$refs = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll',
    'UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.ScreenCaptureModule.dll') | ForEach-Object { "-r:$managed\$_" }
$refs += @("-r:$game\BepInEx\core\BepInEx.dll","-r:$game\BepInEx\core\0Harmony.dll")
$product = Join-Path $project 'build\EtgMultiplayerMod.dll'
# 产品 DLL 放 plugins（与历次成功运行一致）：移出到 probe-reference 会让 FullInspector 的 fiSettings
# 初始化失败（GetTypes 扫到无法解析的程序集），进而 GameStatsManager 初始化失败、探针卡死。
# 产品插件会绑定 UDP，但探针不发起联机；隔离环境无外网连接。
$productFolder = "$bep\plugins"
$null = New-Item -ItemType Directory -Path "$productFolder" -Force
Copy-Item -LiteralPath $product -Destination (Join-Path $productFolder 'EtgMultiplayerMod.dll')
$refs += "-r:$product"
$source = if ($ReportedIssues) { 'ReportedIssuesProbe.cs' } else { 'GenerationProbe.cs' }
$fixture = Join-Path $bep 'plugins\GenerationProbe.dll'
# 不再使用 ProbeSaveIsolationPatcher：本机 BepInEx 无法加载它（"Could not load type"），且它一旦进入
# AppDomain，FullInspector 的 fiSettings 对所有程序集 GetTypes() 时会因 Cecil 依赖无法解析而抛
# ReflectionTypeLoadException，导致 GameOptions/GameStatsManager 初始化反复异常、探针卡死。
# 存档隔离改由 GenerationProbe.Awake 直接覆盖 SaveManager.SavePath（见该文件）。
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -noconfig -nostdlib+ -codepage:65001 `
    -langversion:5 -target:library "-out:$fixture" (Join-Path $PSScriptRoot $source) `
    (Join-Path $PSScriptRoot 'ProbeIsolationEvidence.cs') `
    (Join-Path $PSScriptRoot 'FourPlayerFrameWaitBound.cs') $guard @refs
if ($LASTEXITCODE -ne 0) { throw 'Generation probe compile failed.' }
Write-Output "RUN $run"
if (-not $LaunchGame) {
    Write-Output 'COMPILE-OK NOT-LAUNCHED. Runtime verification requires explicit -LaunchGame.'
    return
}
$argsList = @('--doorstop-enable','true','--doorstop-target',"`"$bep\core\BepInEx.Preloader.dll`"",
    '-windowed','-screen-width','960','-screen-height','540','-logFile',"`"$runtime\player.log`"",
    '-etgm-gen-mode',$Mode,'-etgm-gen-seed',($seeds -join ','),'-etgm-gen-floor',($floors -join ','))
if ($pairList.Count -gt 0) { $argsList += @('-etgm-gen-pairs', (($pairList | ForEach-Object { "$($_.floor):$($_.seed)" }) -join ',')) }
if ($SelfTest -or $SelfTestWrongGuid) { $argsList += '-etgm-gen-self-test' }
if ($SelfTestWrongGuid) { $argsList += '-etgm-gen-self-test-wrong' }
if ($LiveInput) { $argsList += '-etgm-live-input' }
if ($StartupOnly) { $argsList += '-etgm-startup-only' }
    if (Get-Process -Name EtG -ErrorAction SilentlyContinue) {
        throw 'Game appeared during compilation; nothing was stopped or launched.'
    }
    $startedAt = Get-Date
    # Reuse the installed executable path; runtime DLLs and saves remain per-run.
    $windowStyle = if ($LiveInput) { 'Normal' } else { 'Hidden' }
    $process = Start-Process -FilePath $executable -WorkingDirectory $runtime `
        -ArgumentList $argsList -WindowStyle $windowStyle -PassThru
    $ownedStartTime = $process.StartTime
    [ordered]@{pid=$process.Id;startTime=$ownedStartTime.ToUniversalTime().ToString('o');executable=$executable
        runtime=$runtime;productHash=(Get-FileHash -LiteralPath $product).Hash;startupOnly=[bool]$StartupOnly
        mode=$Mode;seeds=@($seeds);floors=@($floors);saveMode=$SaveMode;freshSave=[bool]$FreshSave;reportedIssues=[bool]$ReportedIssues;hostSaveDirectory=$hostSave;clientSaveDirectory=$clientSave;userAuthorizedLive=[bool]$UserAuthorizedLive;saveProtectionWaived=[bool]$SaveProtectionWaived
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'launch.json') -Encoding UTF8
    Write-Output "OWNED PID=$($process.Id)"
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $unresponsiveAt = $null
    while (-not $process.WaitForExit(250)) {
        $process.Refresh()
        if ((Get-Date) -ge $deadline) { $timedOut = $true; break }
        if (-not $process.Responding) {
            if ($null -eq $unresponsiveAt) { $unresponsiveAt = Get-Date }
            if (((Get-Date) - $unresponsiveAt).TotalSeconds -ge 15) { $unresponsive = $true; break }
        } else { $unresponsiveAt = $null }
    }
    $processExited = $process.HasExited
    if ($processExited) { $exitCode = $process.ExitCode }
    Start-Sleep -Seconds 2
    $events = @()
    try {
        $events = @(Get-WinEvent -FilterHashtable @{
            LogName='Application'; StartTime=$startedAt; Id=1000,1001,1002
        } -ErrorAction Stop)
        $faultCheckCompleted = $true
    } catch {
        if ($_.FullyQualifiedErrorId -like 'NoMatchingEventsFound*') { $faultCheckCompleted = $true }
        else { throw }
    }
    foreach ($event in $events) {
        if (Test-ProbeApplicationFault -EventXml ([xml]$event.ToXml()) -ProcessId $process.Id `
            -Executable $executable -StartedAt $ownedStartTime) {
            $osFault = $true
            $event.ToXml() | Out-File -LiteralPath (Join-Path $run "windows-fault-$($event.RecordId).xml") -Encoding UTF8
        }
    }
    $done = Join-Path $runtime 'done.txt'
    if (Test-Path -LiteralPath $done) { $doneText = Get-Content -LiteralPath $done -Raw }
    $playerLog = Join-Path $runtime 'player.log'
    $logText = if (Test-Path -LiteralPath $playerLog) { Get-Content -LiteralPath $playerLog -Raw } else { '' }
    $bepLog = Join-Path $bep 'LogOutput.log'
    if (Test-Path -LiteralPath $bepLog) { $logText += "`n" + (Get-Content -LiteralPath $bepLog -Raw) }
    $generationLog = Join-Path $runtime 'generation.tsv'
    $generationText = if (Test-Path -LiteralPath $generationLog) { Get-Content -LiteralPath $generationLog -Raw } else { '' }
    $lines = if ($generationText) { @($generationText -split '[\r\n]+') } else { @() }
    $workPairs = if ($pairList.Count -gt 0) { @($pairList) } else { @(foreach ($testSeed in $seeds) { foreach ($testFloor in $floors) { [pscustomobject]@{ floor=$testFloor; seed=$testSeed } } }) }
    $seedRoomRows = [Collections.Generic.List[object]]::new()
    foreach ($pair in $workPairs) {
        $testSeed = [int]$pair.seed
        $testFloor = [int]$pair.floor
        $prefix = "$testSeed/$testFloor/"
        $resultLine = ($lines | Where-Object { $_.StartsWith($prefix) -and $_ -match '\tRESULT\t' } | Select-Object -First 1)
        $bossLine = ($lines | Where-Object { $_.StartsWith($prefix) -and $_ -match '\tBOSSROOM\t' } | Select-Object -First 1)
        # 三列判据输入（#77/Lead 2026-10-25）：pin 状态 + 关键 prereq 计数，避免把 prereq/残留读成 seed 效应。
        $preState = ($lines | Where-Object { $_.StartsWith($prefix) -and $_ -match '\tPROBESTATE\t' } | Select-Object -First 1)
        $postState = ($lines | Where-Object { $_.StartsWith($prefix) -and $_ -match '\tPOSTSTATE\t' } | Select-Object -First 1)
        # R2: 字段缺失时原样透传 unobserved(input-missing:<字段>)，绝不把缺失写成 0/空。
        function Read-StateField([string]$line, [string]$name) {
            if (-not $line) { return 'unobserved(input-missing:' + $name + ')' }
            if ($line -match ([regex]::Escape($name) + '=([^\t]+)')) { return $Matches[1] }
            return 'unobserved(input-missing:' + $name + ')'
        }
        $sha = if ($resultLine -and $resultLine -match '\tRESULT\t([0-9A-Fa-f]+)') { $Matches[1] } else { '' }
        $room = if ($bossLine) { ($bossLine -split '\t')[2] } else { '' }
        $pinBeforeClear = Read-StateField $preState 'pinBeforeClear'
        $timesReachedGungeon = Read-StateField $preState 'timesReachedGungeon'
        $gull02Encountered = Read-StateField $preState 'gull02Encountered'
        $gull02EncounteredAfter = Read-StateField $postState 'gull02Encountered'
        $pinAfterGen = Read-StateField $postState 'pinAfterGen'
        $seedRoomRows.Add([pscustomobject]@{ seed=$testSeed; floor=$testFloor; room=$room; dungeonSha=$sha; saveMode=$SaveMode;
            pinBeforeClear=$pinBeforeClear; timesReachedGungeon=$timesReachedGungeon; gull02Encountered=$gull02Encountered;
            gull02EncounteredAfter=$gull02EncounteredAfter; pinAfterGen=$pinAfterGen })
    }
    $seedRoomPath = Join-Path $run 'seed-room.tsv'
    $header = @('seed','floor','room','dungeonSha','saveMode','pinBeforeClear','timesReachedGungeon','gull02Encountered','gull02EncounteredAfter','pinAfterGen') -join [char]9
    $body = @($seedRoomRows | ForEach-Object { @($_.seed,$_.floor,$_.room,$_.dungeonSha,$_.saveMode,$_.pinBeforeClear,$_.timesReachedGungeon,$_.gull02Encountered,$_.gull02EncounteredAfter,$_.pinAfterGen) -join [char]9 })
    @($header) + $body | Set-Content -LiteralPath $seedRoomPath -Encoding UTF8
    $modes = if ($Mode -eq 'all') { @('native','repeat','empty-flags','yield-noise','isolated-noise','uniform-inputs') } else { @($Mode) }
    $labels = @(foreach ($pair in $workPairs) { foreach ($testMode in $modes) { "$($pair.seed)/$($pair.floor)/$testMode" } })
    $failure = Get-ProbeRunFailure -ExitCode $exitCode -DoneText $doneText -PlayerLog $logText `
        -GenerationLog $generationText -ExpectedLabels $labels -ReportedIssues ([bool]$ReportedIssues) `
        -ProcessExited $processExited -FaultCheckCompleted $faultCheckCompleted `
        -TimedOut $timedOut -Unresponsive $unresponsive -OperatingSystemFault $osFault -StartupOnly ([bool]$StartupOnly)
    if (-not $failure) {
        $isolationFile = Join-Path $runtime 'isolation.tsv'
        $isolationText = if (Test-Path -LiteralPath $isolationFile) { Get-Content -LiteralPath $isolationFile -Raw } else { '' }
        $failure = Get-ProbeIsolationFailure -Evidence $isolationText -Runtime $runtime -Executable $executable -ProcessId $process.Id
        # GenerationProbe 直接覆盖 SaveManager.SavePath（preloader patcher 在本机不可用），
        # 因此唯一允许省略的是 preloaderSaveRedirect；其余隔离证据仍必须匹配。
        if ($failure -ceq 'ISOLATION_MISMATCH_preloaderSaveRedirect' -and $SaveProtectionWaived) { $failure = '' }
    }
    if ($failure) { throw "Probe rejected: $failure. Evidence: $run" }
    Write-Output $doneText
    Get-Content -LiteralPath (Join-Path $runtime 'generation.tsv') | Select-String '\tRESULT\t|\tflow\t|^CHECK'
} catch {
    if (-not $failure) { $failure = $_.Exception.Message }
    throw
} finally {
    # Each step is independent: an invalid/disposed process, failing audit or
    # failing receipt must never suppress later read-only audits or release.
    $cleanupFailures = [Collections.Generic.List[string]]::new()
    $processCleanup = $null
    try {
        if ($null -ne $process) {
            $processCleanup = Complete-ProbeOwnedProcess -Process $process -StartedAt $ownedStartTime `
                -Executable $executable -Kind GENERATION -WaitMilliseconds 10000
            if ($null -eq $processCleanup) { throw 'Owned process cleanup returned no evidence.' }
            foreach ($issue in $processCleanup.failures) { $cleanupFailures.Add([string]$issue) }
        }
    } catch { $cleanupFailures.Add('GENERATION_FINALIZATION_FAILED: ' + $_.Exception.Message) }
    try {
        # Never restore, delete or quarantine formal files, including Analytics.
        if ($saveSnapshotTaken) {
            $saveAudit = Get-ProbeSaveAudit -Directory $formalSave -Before $saveSnapshot -ExcludeRelative $saveExcludes
            if ($saveAudit.failures.Count) {
                foreach ($issue in $saveAudit.failures) { $cleanupFailures.Add([string]$issue) }
            }
        }
    } catch { $cleanupFailures.Add('FORMAL_SAVE_AUDIT_FAILED: ' + $_.Exception.Message) }
    try { if ($ownedMutex) { $mutex.ReleaseMutex() } }
    catch { $cleanupFailures.Add('MUTEX_RELEASE_FAILED: ' + $_.Exception.Message) }
    try { $mutex.Dispose() }
    catch { $cleanupFailures.Add('MUTEX_DISPOSE_FAILED: ' + $_.Exception.Message) }
    if ($cleanupFailures.Count) {
        $details = $cleanupFailures -join ', '
        $failure = if ($failure) { $failure + '; ' + $details } else { $details }
    }
    # Publish only AFTER all finalization attempts. Preserve an earlier failure;
    # a receipt error propagates but cannot leak the process/mutex handles.
    try {
        if ($run) {
            [ordered]@{ launched=[bool]$process; executable=$executable; exitCode=$exitCode; timedOut=$timedOut
                processExitObserved=$processExited; windowsFaultCheckCompleted=$faultCheckCompleted
                unresponsive=$unresponsive; windowsFault=$osFault; failure=$failure; probeResult=$doneText
                formalSaveSnapshotTaken=$saveSnapshotTaken; formalSaveHashCount=@($saveHashes).Count; formalSaveAudit=$saveAudit; isolatedSaveHashCount=@($isolatedSaveHashes).Count; seedRoomPath=$seedRoomPath; seedRooms=@($seedRoomRows); cleanupReadOnly=$true
                processCleanup=$processCleanup; cleanupFailures=@($cleanupFailures)
                status=$(if ($failure) { 'FAIL' } elseif ($process) { 'PASS' } else { 'COMPILE_ONLY' })
            } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
        }
    } catch {
        $details = 'PROBE_RESULT_WRITE_FAILED: ' + $_.Exception.Message
        $failure = if ($failure) { $failure + '; ' + $details } else { $details }
        throw
    }
    if ($cleanupFailures.Count) { throw "Probe finalization failed: $failure" }
}
