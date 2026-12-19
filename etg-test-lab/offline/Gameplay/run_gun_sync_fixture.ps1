#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$CaseId = 'gun-sync/cycle-magazine',
    [int]$GunId = 38,
    [string]$Variant = 'default',
    [ValidateSet('A','B')][string]$Owner = 'A',
    [ValidateSet('Functional','Timing')][string]$Observation = 'Functional',
    [ValidateSet('native','room')][string]$CameraView = 'room',
    [ValidateRange(1,240)][int]$FrameRate = 60,
    [ValidateRange(1,1000)][single]$Health = 100,
    [ValidateRange(0.1,30)][single]$Seconds = 2,
    [int]$Seed = 17317,
    [ValidateRange(1025,65533)][int]$BasePort = 19277,
    [ValidateRange(60,900)][int]$TimeoutSeconds = 480,
    [string]$EnemyGuid,
    [string]$CandidateManifest,
    [string]$OutputDirectory,
    [switch]$List,
    [switch]$ValidateOnly,
    [switch]$CompileOnly,
    [switch]$LaunchGame
)

$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$game = Split-Path -Parent $project
$catalogPath = Join-Path $PSScriptRoot '../../fixtures/gun-sync/cases.json'
$catalogHash = (Get-FileHash -LiteralPath $catalogPath -Algorithm SHA256).Hash
$catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json -Depth 40
if ((Get-FileHash -LiteralPath $catalogPath -Algorithm SHA256).Hash -cne $catalogHash) {
    throw 'Case catalog changed during admission.'
}
if ($catalog.schema -ne 1) { throw 'Unsupported gun fixture catalog.' }
if (@($List, $ValidateOnly, $CompileOnly, $LaunchGame).Where({ $_ }).Count -gt 1) {
    throw 'Select one mode: List, ValidateOnly, CompileOnly or LaunchGame.'
}
if ($List) {
    $catalog.cases | Select-Object id,issue,gunIds,variants
    return
}
$selected = @($catalog.cases | Where-Object id -CEQ $CaseId)
if ($selected.Count -ne 1) { throw "Unknown gun fixture case: $CaseId" }
$case = $selected[0]
if ($GunId -notin $case.gunIds) { throw "Gun $GunId is not admitted by $CaseId." }
if ($Variant -cnotin $case.variants) { throw "Variant '$Variant' is not admitted by $CaseId." }
if ($Owner -cnotin $case.ownerRoles) { throw "Owner '$Owner' is not admitted by $CaseId." }
$binding = @($case.variantBindings | Where-Object { $_.gunId -eq $GunId -and $_.variant -ceq $Variant })
if ($binding.Count -ne 1) { throw "Variant '$Variant' is not uniquely bound to gun $GunId." }
if ($EnemyGuid -and $EnemyGuid -cnotmatch '^[0-9a-f]{32}$') { throw 'EnemyGuid must be a native GUID.' }
if ($EnemyGuid -and $CaseId -cne 'gun-sync/enemy-gun-events') { throw 'EnemyGuid is only for enemy-gun-events.' }
$resourcePath = Join-Path $project 'docs\current\gun-discovery-20261016-resources.json'
$resourceHash = (Get-FileHash -LiteralPath $resourcePath -Algorithm SHA256).Hash
if ($resourceHash -cne '6D2C8B05778964D490747A42623AF50DBB9BE89A21A35EA3F8DF4A201E487B02') {
    throw 'Resource catalog changed; review and regenerate the case bindings first.'
}
if ($ValidateOnly) {
    [pscustomobject]@{status='INPUT_VALIDATED_NOT_RUN'; caseId=$CaseId; issue=$case.issue;
        gunId=$GunId; variant=$Variant; owner=$Owner; nativeUnityExecution=$false; productAcceptance=$false}
    return
}

function Assert-GunFixturePath([string]$Path, [string]$Root) {
    $full = [IO.Path]::GetFullPath($Path)
    $prefix = [IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    if (-not $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Gun fixture path is outside its output root: $full"
    }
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

function Get-GunFixtureHash([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}

function Write-GunFixtureJson([string]$Path, $Value) {
    $Value | ConvertTo-Json -Depth 30 | Set-Content -LiteralPath $Path -Encoding utf8NoBOM
}

function Assert-GunFixtureCandidate($Manifest) {
    if ($Manifest.ok -ne $true -or $Manifest.drift -ne $false -or
        $Manifest.mode -cne 'PrivateCompile' -or $Manifest.synthetic.mirror -or
        $Manifest.retained.state -cne 'RETAINED' -or -not $Manifest.retained.path) {
        throw 'Native execution requires a successful nonsynthetic build_review_candidate -RetainCandidate receipt.'
    }
    $candidate = [IO.Path]::GetFullPath($Manifest.retained.path)
    $null = Assert-GunFixturePath $candidate $project
    if ((Get-GunFixtureHash $candidate) -cne $Manifest.retained.sha256 -or
        $Manifest.retained.sha256 -cne $Manifest.candidate.sha256) { throw 'Candidate bytes differ from the build receipt.' }
    $sourcePaths = @(Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs' -File |
        ForEach-Object FullName | Sort-Object)
    $recordPaths = @($Manifest.identityFence.sources.rows | ForEach-Object path | Sort-Object)
    if ($sourcePaths.Count -eq 0 -or $sourcePaths.Count -ne $recordPaths.Count -or
        @((Compare-Object $sourcePaths $recordPaths)).Count) { throw 'Candidate source membership differs from current src.' }
    foreach ($group in @('sources','resources','references')) {
        foreach ($row in $Manifest.identityFence.$group.rows) {
            if ($row.state -cne 'PRESENT' -or (Get-GunFixtureHash $row.path) -cne $row.sha256) {
                throw "Candidate input drift: $group/$($row.name)"
            }
        }
    }
    return $candidate
}

if ($LaunchGame -and -not $CandidateManifest) { throw 'LaunchGame requires CandidateManifest from tools/build_review_candidate.ps1 -RetainCandidate.' }
$candidateRecord = $null
$candidate = $null
if ($CandidateManifest) {
    $candidateRecord = Get-Content -LiteralPath $CandidateManifest -Raw | ConvertFrom-Json -Depth 40
    $candidate = Assert-GunFixtureCandidate $candidateRecord
}
if ($LaunchGame -and (Get-Process -Name EtG -ErrorAction SilentlyContinue)) {
    throw 'Existing EtG detected; nothing stopped or launched.'
}
$build = Join-Path $project 'build'
$runId = [guid]::NewGuid().ToString('N')
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) }
    else { Join-Path $build ('gun-sync-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $runId.Substring(0,8)) }
$run = Assert-GunFixturePath $run $build
if (Test-Path -LiteralPath $run) { throw 'OutputDirectory must be a fresh build child.' }
$compiled = Join-Path $run 'compiled'
$inputs = Join-Path $run 'inputs'
$owners = [Collections.Generic.List[object]]::new()
$cleanupFailures = [Collections.Generic.List[string]]::new()
$generatedDirectories = [Collections.Generic.List[string]]::new()
$status = 'NOT_STARTED'
$failure = ''
$nativeLaunched = $false
$locked = $false
$saveBefore = $null
# Analytics is Unity telemetry, not formal save state; audit classifies it as excluded
# evidence while the baseline snapshot stays complete so the raw diff remains visible.
$saveAuditExclusions = @('Analytics')
$saveAuditExcludedReason = 'unity-analytics-non-save'
$formal = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$formalFiles = @()
$started = Get-Date
$mutex = [Threading.Mutex]::new($false, 'Local\EtgmGenerationProbe')
. (Join-Path $PSScriptRoot '../../probes/ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot '../../probes/ProbeAuthorizedLive.ps1')
. (Join-Path $PSScriptRoot '../../probes/ProbeWindowLayout.ps1')
$sourceFiles = @('GunSyncFixture.cs','GunSyncFixtureActions.cs','GunSyncFixtureObservers.cs',
    'GunSyncRoomCamera.cs','ProbePlatformIsolation.cs','ProbePlatformPolicy.cs','ProbeSaveIsolationPatcher.cs',
    'ProbePlatformIsolationPatcher.cs')
$identity = [Collections.Generic.List[object]]::new()
try {
    try { $locked = $mutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $locked = $true }
    if (-not $locked) { throw 'Another controlled native probe owns the shared mutex.' }
    $null = New-Item -ItemType Directory -Path $run,$compiled,$inputs
    $generatedDirectories.Add($compiled)
    $generatedDirectories.Add($inputs)
    Copy-Item -LiteralPath $catalogPath -Destination (Join-Path $run 'cases.json')
    if ((Get-GunFixtureHash (Join-Path $run 'cases.json')) -cne $catalogHash) { throw 'Case catalog changed before freeze.' }
    # Unity JsonUtility cannot parse the full ~349KB catalog at runtime, so freeze a trimmed
    # view of exactly the selected case: same shape, only fields the fixture action classes read.
    $actionBindingFields = @('controller','resourceIdentity','enemyClass','enemyName','enemyGuid',
        'controllerIndex','moduleIndex','levelIndex','synergy','targetGunId','partnerGunId',
        'sourceGunId','trigger','fireType','aimType','numToTrigger','shouldUseGunReload','tier',
        'friendshipRank','targetGunIds','usesMultipleGuns','onlyOnEmptyReload','chargeTime',
        'duration','fireDuration')
    $actionBindings = @(foreach ($caseBinding in @($case.variantBindings)) {
        $trimmedBinding = [ordered]@{variant=$caseBinding.variant; gunId=$caseBinding.gunId}
        foreach ($field in $actionBindingFields) {
            $value = $caseBinding.$field
            if ($null -ne $value) { $trimmedBinding[$field] = $value }
        }
        $trimmedBinding
    })
    $actionCaseView = [ordered]@{id=$case.id; issue=$case.issue}
    if ($null -ne $case.key) { $actionCaseView['key'] = $case.key }
    $actionCaseView['gunIds'] = @($case.gunIds)
    $actionCaseView['variants'] = @($case.variants)
    $actionCaseView['ownerRoles'] = @($case.ownerRoles)
    $actionCaseView['variantBindings'] = @($actionBindings)
    $actionCaseJson = [ordered]@{schema=1; cases=@($actionCaseView)} | ConvertTo-Json -Depth 8
    $actionCasePath = Join-Path $run 'action-case.json'
    [IO.File]::WriteAllText($actionCasePath, $actionCaseJson, [Text.UTF8Encoding]::new($false))
    $actionCaseSha256 = Get-GunFixtureHash $actionCasePath
    $identity.Add([ordered]@{path=$actionCasePath; sha256=$actionCaseSha256; kind='action-case'})
    $actionCaseCheck = Get-Content -LiteralPath $actionCasePath -Raw | ConvertFrom-Json -Depth 8
    $checkCases = @($actionCaseCheck.cases)
    $checkCase = if ($checkCases.Count -eq 1) { $checkCases[0] } else { $null }
    $checkBindings = @(if ($checkCase) { @($checkCase.variantBindings) |
        Where-Object { $_.variant -ceq $Variant -and $_.gunId -eq $GunId } })
    $checkOwners = @(if ($checkCase) { @($checkCase.ownerRoles) })
    if ($actionCaseCheck.schema -ne 1 -or $null -eq $checkCase -or $checkCase.id -cne $CaseId -or
        $checkBindings.Count -ne 1 -or $Owner -cnotin $checkOwners) {
        throw ('action-case.json self-check failed: schema=' + $actionCaseCheck.schema +
            ' cases=' + $checkCases.Count + ' id=' + $(if ($checkCase) { $checkCase.id } else { '' }) +
            ' binding=' + $checkBindings.Count + ' owners=' + ($checkOwners -join ','))
    }
    foreach ($name in $sourceFiles) {
        $source = Join-Path $PSScriptRoot $(switch -Exact ($name) { 'GunSyncFixture.cs' {'../../support/GunSyncFixture.cs';break} 'GunSyncFixtureActions.cs' {'../../support/GunSyncFixtureActions.cs';break} 'GunSyncFixtureObservers.cs' {'../../support/GunSyncFixtureObservers.cs';break} 'GunSyncRoomCamera.cs' {'../World/GunSyncRoomCamera.cs';break} 'ProbeAuthorizedLive.ps1' {'../../probes/ProbeAuthorizedLive.ps1';break} 'ProbePlatformIsolation.cs' {'../../probes/ProbePlatformIsolation.cs';break} 'ProbePlatformIsolationPatcher.cs' {'../../probes/ProbePlatformIsolationPatcher.cs';break} 'ProbePlatformPolicy.cs' {'../../probes/ProbePlatformPolicy.cs';break} 'ProbeRunRules.ps1' {'../../probes/ProbeRunRules.ps1';break} 'ProbeSaveIsolationPatcher.cs' {'../../probes/ProbeSaveIsolationPatcher.cs';break} 'ProbeWindowLayout.ps1' {'../../probes/ProbeWindowLayout.ps1';break} default {$name} })
        $hash = Get-GunFixtureHash $source
        $frozen = Join-Path $inputs $name
        Copy-Item -LiteralPath $source -Destination $frozen
        if ((Get-GunFixtureHash $frozen) -cne $hash) { throw "Fixture freeze drift: $name" }
        $identity.Add([ordered]@{path=$source; sha256=$hash; kind='fixture-source'})
    }
    foreach ($source in @($PSCommandPath, $catalogPath, $resourcePath,
        (Join-Path $PSScriptRoot '../../probes/ProbeRunRules.ps1'), (Join-Path $PSScriptRoot '../../probes/ProbeAuthorizedLive.ps1'),
        (Join-Path $PSScriptRoot '../../probes/ProbeWindowLayout.ps1'))) {
        $identity.Add([ordered]@{path=$source; sha256=(Get-GunFixtureHash $source); kind='input'})
    }
    $managed = Join-Path $game 'EtG_Data\Managed'
    $references = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
        'Assembly-CSharp-firstpass.dll','PlayMaker.dll','UnityEngine.dll','UnityEngine.CoreModule.dll',
        'UnityEngine.PhysicsModule.dll','UnityEngine.Physics2DModule.dll','UnityEngine.AnimationModule.dll',
        'UnityEngine.ParticleSystemModule.dll','UnityEngine.JSONSerializeModule.dll',
        'UnityEngine.ScreenCaptureModule.dll') | ForEach-Object { Join-Path $managed $_ }
    $references += @((Join-Path $game 'BepInEx\core\BepInEx.dll'),(Join-Path $game 'BepInEx\core\0Harmony.dll'))
    foreach ($reference in $references) {
        $identity.Add([ordered]@{path=$reference; sha256=(Get-GunFixtureHash $reference); kind='reference'})
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $identity.Add([ordered]@{path=$compiler; sha256=(Get-GunFixtureHash $compiler); kind='compiler'})
    $fixture = Join-Path $compiled 'GunSyncFixture.dll'
    $compileArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5',
        '-target:library',"-out:$fixture")
    $compileArgs += @('GunSyncFixture.cs','GunSyncFixtureActions.cs','GunSyncFixtureObservers.cs',
        'GunSyncRoomCamera.cs','ProbePlatformIsolation.cs','ProbePlatformPolicy.cs') | ForEach-Object { Join-Path $inputs $_ }
    $compileArgs += $references | ForEach-Object { "-r:$_" }
    $compileLog = @(& $compiler @compileArgs 2>&1)
    $compileCode = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8NoBOM
    if ($compileCode -ne 0) { throw ('Gun fixture compile failed: ' + ($compileLog -join "`n")) }
    $fixtureHash = Get-GunFixtureHash $fixture
    $patcher = Join-Path $compiled 'ProbeEarlyIsolation.dll'
    $patcherArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5',
        '-target:library',"-out:$patcher","-r:$managed\mscorlib.dll","-r:$managed\System.dll",
        "-r:$managed\System.Core.dll","-r:$game\BepInEx\core\Mono.Cecil.dll")
    $patcherArgs += @('ProbeSaveIsolationPatcher.cs','ProbePlatformIsolationPatcher.cs',
        'ProbePlatformPolicy.cs') | ForEach-Object { Join-Path $inputs $_ }
    $patcherLog = @(& $compiler @patcherArgs 2>&1)
    $patcherCode = $LASTEXITCODE
    $patcherLog | Set-Content -LiteralPath (Join-Path $run 'patcher-compile.log') -Encoding utf8NoBOM
    if ($patcherCode -ne 0) { throw ('Preloader compile failed: ' + ($patcherLog -join "`n")) }
    foreach ($row in $identity) {
        if ((Get-GunFixtureHash $row.path) -cne $row.sha256) { throw "Input changed during compile: $($row.path)" }
    }
    Write-GunFixtureJson (Join-Path $run 'source-identities.json') @($identity.ToArray())
    $request = [ordered]@{schema=1; issue=$case.issue; caseId=$CaseId; gunId=$GunId; variant=$Variant;
        ownerRole=$Owner; observation=$Observation.ToLowerInvariant(); cameraView=$CameraView; seed=$Seed; seconds=$Seconds;
        frameRate=$FrameRate; health=$Health; enemyGuid=$EnemyGuid; runId=$runId;
        candidateSha256=$(if ($candidateRecord) {$candidateRecord.retained.sha256} else {''});
        fixtureSha256=$fixtureHash; resourceSha256=$resourceHash;
        catalogSha256=$catalogHash; actionCaseSha256=$actionCaseSha256}
    Write-GunFixtureJson (Join-Path $run 'request.json') $request
    $status = 'COMPILED_NOT_RUN'
    if ($LaunchGame) {
    # The standing project authorization does not establish native storage isolation.
    Assert-ProbeLaunchMode -LaunchRequested $true -UserAuthorizedLive $true -SaveProtectionWaived $true
    Write-GunFixtureJson (Join-Path $run 'authorization.json') ([ordered]@{
        source='docs/current/NATIVE_TEST_AUTHORIZATION.md'; nativeStorageIsolationVerified=$false;
        scope='one named gun case; two controlled peers; no formal plugin deployment'; saveBackupRetained=$true})
    $backup = Join-Path $run 'formal-save-backup'
    $null = New-Item -ItemType Directory -Path $backup
    $saveBefore = @(Get-ProbeSaveSnapshot -Directory $formal)
    Copy-ProbeFullSaveBackup -Directory $formal -Before $saveBefore -Destination $backup
    Write-GunFixtureJson (Join-Path $run 'save-before.json') $saveBefore
    foreach ($relative in @('EtG.exe','steam_appid.txt','doorstop_config.ini',
        'BepInEx\plugins\EtgMultiplayerMod.dll','BepInEx\config\com.local.etg.multiplayer.cfg')) {
        $path = Join-Path $game $relative
        $formalFiles += [ordered]@{path=$path; sha256=(Get-GunFixtureHash $path)}
    }
    Write-GunFixtureJson (Join-Path $run 'formal-files-before.json') $formalFiles
    $null = Assert-GunFixtureCandidate $candidateRecord
    $frozenCandidate = Join-Path $inputs 'EtgMultiplayerMod.dll'
    Copy-Item -LiteralPath $candidate -Destination $frozenCandidate
    if ((Get-GunFixtureHash $frozenCandidate) -cne $request.candidateSha256) { throw 'Candidate freeze changed.' }
    $grid = Get-ProbeWindowGrid -RoleCount 2
    $exe = Join-Path $game 'EtG.exe'
    foreach ($port in @($BasePort,($BasePort + 1))) {
        $socket = [Net.Sockets.UdpClient]::new()
        try { $socket.Client.Bind([Net.IPEndPoint]::new([Net.IPAddress]::Any, $port)) }
        finally { $socket.Dispose() }
    }
    $staggerWaitedMs = -1
    foreach ($role in @('A','B')) {
        if (Get-Process -Name EtG -ErrorAction SilentlyContinue | Where-Object Id -NotIn @($owners | ForEach-Object pid)) {
            throw 'Unowned game appeared; no further process launched.'
        }
        $runtime = Join-Path $run $role
        $bep = Join-Path $runtime 'BepInEx'
        $null = New-Item -ItemType Directory -Path "$bep\plugins","$bep\patchers","$bep\config","$runtime\save"
        $generatedDirectories.Add($bep)
        $generatedDirectories.Add((Join-Path $runtime 'save'))
        Copy-Item -LiteralPath "$game\BepInEx\core" -Destination "$bep\core" -Recurse
        Copy-Item -LiteralPath $fixture,$frozenCandidate -Destination "$bep\plugins"
        Copy-Item -LiteralPath $patcher -Destination "$bep\patchers"
        foreach ($file in Get-ChildItem -LiteralPath $formal -Filter 'Slot*' -File) {
            if ($role -eq 'A' -or $file.Extension -eq '.options') { Copy-Item -LiteralPath $file.FullName -Destination "$runtime\save" }
        }
        [IO.File]::WriteAllText((Join-Path $runtime 'generation-probe-owned.txt'), $run)
        [IO.File]::WriteAllText("$bep\config\com.local.etg.multiplayer.cfg", "[Network]`r`n")
        $index = if ($role -eq 'A') {0} else {1}
        $cell = Get-ProbeWindowCell -Index $index -Grid $grid
        $arguments = @('--doorstop-enable','true','--doorstop-target',"`"$bep\core\BepInEx.Preloader.dll`"",
            '-windowed','-screen-width',"$($grid.clientWidth)",'-screen-height',"$($grid.clientHeight)",
            '-screen-fullscreen','0','-etgm-window',"$($grid.clientWidth)x$($grid.clientHeight)",
            '-etgm-pos',"$($cell.x),$($cell.y)",'-etgm-listen',"$($BasePort+$index)",'-etgm-tag',$role,
            '-etgm-camera-view',$CameraView,
            '-etgm-gun-root',"`"$run`"",'-etgm-godmode','false',
            '-etgm-client-id',('00000000-0000-0000-0000-{0:d12}' -f ($index+1)),
            '-logFile',"`"$runtime\player.log`"")
        if ($role -eq 'A') { $arguments += '-etgm-autohost' }
        else { $arguments += @('-etgm-connect',"127.0.0.1:$BasePort") }
        $process = Start-Process -FilePath $exe -WorkingDirectory $runtime -ArgumentList $arguments -WindowStyle Hidden -PassThru
        $ownerRecord = [pscustomobject]@{role=$role; process=$process; pid=$process.Id; start=$process.StartTime;
            runtime=$runtime; executable=$exe}
        $owners.Add($ownerRecord)
        $nativeLaunched = $true
        $launch = [ordered]@{pid=$process.Id;
            started=$process.StartTime.ToString('o'); executable=$exe; arguments=$arguments;
            candidateSha256=$request.candidateSha256; fixtureSha256=$fixtureHash;
            actionCaseSha256=$actionCaseSha256}
        if ($role -eq 'B') {
            $launch['staggerWaitedMs'] = $staggerWaitedMs
            $launch['staggerSignal'] = 'A:native player'
        }
        Write-GunFixtureJson (Join-Path $runtime 'launch.json') $launch
        if ($role -eq 'A') {
            # Wait, bounded by the run's own timeout, until A's existing fixture readiness line
            # is on disk, then let B launch; a timeout fails the run instead of letting both race.
            $staggerStart = Get-Date
            $staggerMarker = Join-Path $runtime 'gun-events.tsv'
            $staggerDeadline = $staggerStart.AddSeconds($TimeoutSeconds)
            $staggerSeen = $false
            while ((Get-Date) -lt $staggerDeadline) {
                $staggerText = ''
                if (Test-Path -LiteralPath $staggerMarker) {
                    # The fixture holds the TSV open for append: take a shared read and treat a
                    # sharing violation as not ready yet; any other IO failure still surfaces.
                    $stream = $null
                    try {
                        $stream = [IO.File]::Open($staggerMarker, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
                        $reader = [IO.StreamReader]::new($stream)
                        try { $staggerText = $reader.ReadToEnd() } finally { $reader.Dispose() }
                    } catch [System.IO.IOException] { $staggerText = '' }
                    finally { if ($stream) { $stream.Dispose() } }
                    if ($staggerText -match '\tready\tnative player') { $staggerSeen = $true; break }
                }
                Start-Sleep -Milliseconds 250
            }
            if (-not $staggerSeen) { throw "A did not log 'ready native player' before B launch (stagger timeout)." }
            $staggerWaitedMs = [int]((Get-Date) - $staggerStart).TotalMilliseconds
        }
    }
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while (@($owners | Where-Object { -not $_.process.HasExited }).Count) {
        if ((Get-Date) -gt $deadline) { throw 'Gun fixture native run timed out.' }
        foreach ($ownerRecord in $owners) {
            $ownerRecord.process.Refresh()
            $runtime = $ownerRecord.runtime
            if (Test-Path -LiteralPath (Join-Path $runtime 'fixture-error.txt')) {
                throw ("Native fixture failed in $($ownerRecord.role): " +
                    [IO.File]::ReadAllText((Join-Path $runtime 'fixture-error.txt')))
            }
            $heartbeat = Join-Path $runtime 'frame-heartbeat.txt'
            if (-not $ownerRecord.process.HasExited -and (Test-Path -LiteralPath $heartbeat) -and
                ((Get-Date).ToUniversalTime() - (Get-Item -LiteralPath $heartbeat).LastWriteTimeUtc).TotalSeconds -gt 30) {
                throw "Frame heartbeat stalled: $($ownerRecord.role)"
            }
        }
        Start-Sleep -Milliseconds 500
    }
    foreach ($ownerRecord in $owners) {
        if ($ownerRecord.process.ExitCode -ne 0) { throw "Game exit code $($ownerRecord.process.ExitCode): $($ownerRecord.role)" }
        $resultPath = Join-Path $ownerRecord.runtime 'gun-result.json'
        $result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
        if ($result.runId -cne $runId -or $result.status -cnotin @('OBSERVED_REVIEW_REQUIRED','OBSERVED_PARTIAL') -or
            -not $result.inputRestored -or $result.frameRows -le 0 -or $result.observationDrops -ne 0) {
            throw "Native gun receipt incomplete: $($ownerRecord.role)"
        }
    }
    $status = 'OBSERVED_REVIEW_REQUIRED'
    }
} catch {
    $status = 'FIXTURE_ERROR'
    $failure = $_.Exception.Message
} finally {
    foreach ($ownerRecord in $owners) {
        $errorText = Stop-ProbeOwnedProcess -Process $ownerRecord.process -StartedAt $ownerRecord.start -Executable $ownerRecord.executable
        if ($errorText) { $cleanupFailures.Add("$($ownerRecord.role): $errorText") }
    }
    if (Test-Path -LiteralPath $run) {
        if ($null -ne $saveBefore) {
            $audit = Get-ProbeSaveAudit -Directory $formal -Before $saveBefore -ExcludeRelative $saveAuditExclusions -ExcludedReason $saveAuditExcludedReason
            Write-GunFixtureJson (Join-Path $run 'save-after-audit.json') $audit
            if ($audit.failures.Count) { $cleanupFailures.Add('Formal save audit changed; backup retained, no automatic restore.') }
            else { $generatedDirectories.Add((Join-Path $run 'formal-save-backup')) }
        }
        foreach ($row in $formalFiles) {
            if ((Get-GunFixtureHash $row.path) -cne $row.sha256) { $cleanupFailures.Add("Formal file changed: $($row.path)") }
        }
        $beforeBytes = [long](Get-ChildItem -LiteralPath $run -Recurse -File -Force | Measure-Object Length -Sum).Sum
        $removed = [Collections.Generic.List[string]]::new()
        try {
            if ($cleanupFailures.Count) { throw 'Cleanup retained due to unverified exit or audit.' }
            foreach ($process in Get-CimInstance Win32_Process) {
                if ($process.ProcessId -eq $PID) { continue }
                if (($process.ExecutablePath -and $process.ExecutablePath.StartsWith($run + '\',[StringComparison]::OrdinalIgnoreCase)) -or
                    ($process.CommandLine -and $process.CommandLine.Contains($run))) {
                    throw "Output still has a live consumer: $($process.ProcessId)"
                }
            }
            foreach ($path in $generatedDirectories) {
                if (-not (Test-Path -LiteralPath $path)) { continue }
                $resolved = Assert-GunFixturePath $path $run
                foreach ($item in Get-ChildItem -LiteralPath $resolved -Recurse -Force) {
                    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Generated tree contains a link: $($item.FullName)" }
                }
                Remove-Item -LiteralPath $resolved -Recurse -Force
                $removed.Add([IO.Path]::GetRelativePath($run,$resolved))
            }
        } catch { $cleanupFailures.Add($_.Exception.Message) }
        $afterBytes = [long](Get-ChildItem -LiteralPath $run -Recurse -File -Force | Measure-Object Length -Sum).Sum
        Write-GunFixtureJson (Join-Path $run 'cleanup.json') ([ordered]@{
            status=$(if ($cleanupFailures.Count) {'BLOCKED'} else {'CLEANED'});
            beforeBytes=$beforeBytes; afterBytes=$afterBytes; removed=@($removed.ToArray());
            retained='request, source identities, compile diagnostics, native observations/screenshots and launch/audit receipts, action-case.json';
            failures=@($cleanupFailures.ToArray())})
        Write-GunFixtureJson (Join-Path $run 'run-result.json') ([ordered]@{
            schema=1; status=$status; error=$failure; issue=$case.issue; caseId=$CaseId; gunId=$GunId;
            variant=$Variant; ownerRole=$Owner; runId=$runId; observation=$Observation;
            nativeUnityExecution=$nativeLaunched; productAcceptance=$false; cameraView=$CameraView;
            started=$started.ToString('o'); completed=(Get-Date).ToString('o');
            cleanup=$(if ($cleanupFailures.Count) {'BLOCKED'} else {'CLEANED'})})
        Write-Output "$status $run"
    }
    foreach ($ownerRecord in $owners) { $ownerRecord.process.Dispose() }
    if ($locked) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}
if ($status -eq 'FIXTURE_ERROR' -or $cleanupFailures.Count) {
    throw ("Gun fixture incomplete: $failure " + ($cleanupFailures -join '; '))
}
