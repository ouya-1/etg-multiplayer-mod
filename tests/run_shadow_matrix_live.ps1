#requires -Version 7.0
param(
    [int]$TimeoutSeconds = 240,
    [int]$BasePort = 19377,
    [int]$Seed = 17317,
    [string]$GameRoot,
    [string]$CandidateDll,
    [switch]$ExternalGuns,
    [switch]$MenuInput,
    [ValidateSet('Same','Swapped')][string]$ExternalLayout = 'Same',
    # Optional successful run of the baseline DLL, made with this same runner, seed and layout.
    [string]$CompareTo,
    [ValidateSet('Combat','Visual')][string]$CharacterMode,
    # Visual is a correctness/counterexample run, never a frame-time baseline.
    [ValidateSet('Visual','Combat')][string]$ShotMode
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = if ($GameRoot) { (Resolve-Path -LiteralPath $GameRoot).Path } else { Split-Path -Parent $project }
$build = Join-Path $project 'build'
if ($GameRoot -and -not $CandidateDll) { throw 'A separate game root requires the explicit BuildOnly candidate.' }
$candidate = if ($CandidateDll) { (Resolve-Path -LiteralPath $CandidateDll).Path } else { Join-Path $build 'EtgMultiplayerMod.dll' }
if ((Split-Path -Leaf $candidate) -ne 'EtgMultiplayerMod.dll' -or $candidate -notmatch '[\\/]build[\\/]') {
    throw 'Expected a BuildOnly candidate, never an installed plugin.'
}
if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
    throw "Missing built candidate: $candidate. Run build_and_run.ps1 -BuildOnly first."
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) {
    throw 'An EtG process is already running; close it before running dual-instance test.'
}

. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
. (Join-Path $PSScriptRoot 'ProbeWindowLayout.ps1')
. (Join-Path $PSScriptRoot 'ShadowMatrixWindow.ps1')
Add-Type -AssemblyName System.Drawing

$visual = $CharacterMode -eq 'Visual'
$shotVisual = $ShotMode -eq 'Visual'
$stockCombat = $ShotMode -eq 'Combat'
if ((@([bool]$ExternalGuns, [bool]$MenuInput, [bool]$CharacterMode, [bool]$ShotMode) | Where-Object { $_ }).Count -gt 1) { throw 'Select one special scenario.' }
if ($MenuInput -and $CompareTo) { throw '-MenuInput is a functional scenario, not a frame-time comparison.' }
if ($visual -and $CompareTo) { throw 'Visual records identity and resources; use Combat for a comparable frame window.' }
if ($shotVisual -and $CompareTo) { throw 'Shot Visual is not a comparable frame sample.' }
$registerGuns = $ExternalGuns -or $shotVisual
if (-not $registerGuns -and $PSBoundParameters.ContainsKey('ExternalLayout')) { throw 'ExternalLayout requires ExternalGuns or ShotMode Visual.' }
$scenario = if ($MenuInput) { 'menu' } elseif ($CharacterMode) { 'char-' + $CharacterMode.ToLowerInvariant() } elseif ($shotVisual) { 'shot-visual-' + $ExternalLayout.ToLowerInvariant() } elseif ($stockCombat) { 'char-combat' } elseif ($ExternalGuns) { 'external-' + $ExternalLayout.ToLowerInvariant() } else { 'matrix' }
$framePlan = if ($CharacterMode -or $stockCombat) { 'stock-ak-bidirectional-4s-v1' } else { 'fixed-fire-v1' }
$runId = "shadow-$scenario-" + (Get-Date -Format 'yyyyMMdd-HHmmss')
# Only completed, protected runs have a frame report. A refused lobby is never a baseline sample.
if ($CompareTo) {
    $baseline = Get-Content -Raw -LiteralPath (Join-Path $CompareTo 'frame-report.json') | ConvertFrom-Json
    if ($baseline.scenario -ne $scenario -or $baseline.seed -ne $Seed -or $baseline.framePlan -ne $framePlan) {
        throw 'CompareTo requires the same scenario, external slot layout, seed and sampling plan.'
    }
}
$run = Join-Path $build $runId
$compiled = Join-Path $run 'compiled'
$inputs = Join-Path $run 'inputs'
$formal = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$formalFiles = @()
$owners = [Collections.Generic.List[object]]::new()
$mutex = [Threading.Mutex]::new($false, 'Local\EtgmGenerationProbe')
$locked = $false
$saveBefore = $null

function Get-MatrixInstallation {
    foreach ($relative in @('EtG.exe','UnityPlayer.dll','winhttp.dll','steam_appid.txt','doorstop_config.ini',
        'EtG_Data\Managed\Assembly-CSharp.dll','BepInEx\core\BepInEx.Preloader.dll',
        'BepInEx\plugins\EtgMultiplayerMod.dll','BepInEx\config\com.local.etg.multiplayer.cfg')) {
        $path = Join-Path $game $relative
        [pscustomobject]@{relative=$relative; sha256=$(if (Test-Path -LiteralPath $path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash } else { 'ABSENT' })}
    }
}

try {
    try { $locked = $mutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $locked = $true }
    if (-not $locked) { throw 'Another controlled native probe owns Local\EtgmGenerationProbe.' }

    $null = New-Item -ItemType Directory -Path $run, $compiled, $inputs
    Assert-ProbeLaunchMode -LaunchRequested $true -UserAuthorizedLive $true -SaveProtectionWaived $true

    $backup = Join-Path $run 'formal-save-backup'
    $null = New-Item -ItemType Directory -Path $backup
    $saveBefore = @(Get-ProbeSaveSnapshot -Directory $formal)
    Copy-ProbeFullSaveBackup -Directory $formal -Before $saveBefore -Destination $backup

    $saveBefore | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'save-before.json')
    $formalFiles = @(Get-MatrixInstallation)
    $formalFiles | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'installation-before.json')
    [IO.File]::WriteAllText((Join-Path $run 'candidate-source.txt'), $candidate)
    Copy-Item -LiteralPath $candidate -Destination $compiled
    $candidate = Join-Path $compiled 'EtgMultiplayerMod.dll'

    $request = [ordered]@{runId=$runId; seed=$Seed; swapExternal=($registerGuns -and $ExternalLayout -eq 'Swapped')}
    if ($CharacterMode) { $request.characterVisual = $visual }
    $requestJson = $request | ConvertTo-Json
    [IO.File]::WriteAllText((Join-Path $run 'matrix-request.json'), $requestJson, [Text.UTF8Encoding]::new($false))

    foreach ($name in @('ShadowMatrixProbe.cs','ShadowMatrixAudio.cs','ProbePlatformIsolation.cs','ProbePlatformPolicy.cs',
        'ProbeSaveIsolationPatcher.cs','ProbePlatformIsolationPatcher.cs','ShadowMatrixAudioPatcher.cs')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $inputs $name)
    }

    $managed = Join-Path $game 'EtG_Data\Managed'
    $references = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
        'Assembly-CSharp-firstpass.dll','PlayMaker.dll','UnityEngine.dll','UnityEngine.CoreModule.dll',
        'UnityEngine.PhysicsModule.dll','UnityEngine.Physics2DModule.dll','UnityEngine.AnimationModule.dll',
        'UnityEngine.ParticleSystemModule.dll','UnityEngine.JSONSerializeModule.dll',
        'UnityEngine.AudioModule.dll','UnityEngine.ScreenCaptureModule.dll') | ForEach-Object { Join-Path $managed $_ }
    $references += @((Join-Path $game 'BepInEx\core\BepInEx.dll'), (Join-Path $game 'BepInEx\core\0Harmony.dll'))

    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $probeDll = Join-Path $compiled 'ShadowMatrixProbe.dll'
    $probeArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5',
        '-target:library',"-out:$probeDll")
    $probeArgs += @('ShadowMatrixProbe.cs','ShadowMatrixAudio.cs','ProbePlatformIsolation.cs','ProbePlatformPolicy.cs') |
        ForEach-Object { Join-Path $inputs $_ }
    $probeArgs += $references | ForEach-Object { "-r:$_" }
    if ($registerGuns) {
        $extra = Join-Path $inputs 'ShadowMatrixExternalGuns.cs'
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ShadowMatrixExternalGuns.cs') -Destination $extra
        $probeArgs += @('-define:MATRIX_EXTERNAL_GUNS', $extra)
    }
    if ($CharacterMode) {
        $extra = Join-Path $inputs 'ShadowMatrixCharacters.cs'
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ShadowMatrixCharacters.cs') -Destination $extra
        $probeArgs += @('-define:MATRIX_CHARACTERS', $extra)
    }
    if ($ShotMode) {
        $extra = Join-Path $inputs 'ShadowMatrixShots.cs'
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ShadowMatrixShots.cs') -Destination $extra
        $probeArgs += @($(if ($shotVisual) { '-define:MATRIX_SHOT_VISUAL' } else { '-define:MATRIX_STOCK_COMBAT' }), $extra)
    }
    if ($MenuInput) {
        $extra = Join-Path $inputs 'ShadowMatrixMenuInput.cs'
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ShadowMatrixMenuInput.cs') -Destination $extra
        $probeArgs += @('-define:MATRIX_MENU_INPUT', $extra)
    }
    $compileOut = @(& $compiler @probeArgs 2>&1)
    $compileOut | Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8NoBOM
    if ($LASTEXITCODE -ne 0) { throw ("ShadowMatrixProbe compile failed:`n" + ($compileOut -join "`n")) }

    $patcherDll = Join-Path $compiled 'ProbeEarlyIsolation.dll'
    $patcherArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5',
        '-target:library',"-out:$patcherDll","-r:$managed\mscorlib.dll","-r:$managed\System.dll",
        "-r:$managed\System.Core.dll","-r:$game\BepInEx\core\Mono.Cecil.dll")
    $patcherArgs += @('ProbeSaveIsolationPatcher.cs','ProbePlatformIsolationPatcher.cs','ShadowMatrixAudioPatcher.cs','ProbePlatformPolicy.cs') |
        ForEach-Object { Join-Path $inputs $_ }
    $patcherOut = @(& $compiler @patcherArgs 2>&1)
    $patcherOut | Set-Content -LiteralPath (Join-Path $run 'patcher-compile.log') -Encoding utf8NoBOM
    if ($LASTEXITCODE -ne 0) { throw ("Preloader compile failed:`n" + ($patcherOut -join "`n")) }

    $exe = Join-Path $game 'EtG.exe'
    foreach ($port in @($BasePort, ($BasePort + 1))) {
        $sock = [Net.Sockets.UdpClient]::new()
        try { $sock.Client.Bind([Net.IPEndPoint]::new([Net.IPAddress]::Any, $port)) }
        finally { $sock.Dispose() }
    }

    foreach ($role in @('A', 'B')) {
        if (Get-Process -Name EtG -ErrorAction SilentlyContinue | Where-Object Id -NotIn @($owners | ForEach-Object pid)) {
            throw 'Unowned EtG process appeared during launch.'
        }
        $runtime = Join-Path $run $role
        $bep = Join-Path $runtime 'BepInEx'
        $null = New-Item -ItemType Directory -Path "$bep\plugins", "$bep\patchers", "$bep\config", "$runtime\save"
        $steamAppIdPath = Join-Path $game 'steam_appid.txt'
        if (Test-Path -LiteralPath $steamAppIdPath) {
            Copy-Item -LiteralPath $steamAppIdPath -Destination $runtime
        }
        $env:SteamAppId = '311690'
        Copy-Item -LiteralPath "$game\BepInEx\core" -Destination "$bep\core" -Recurse
        Copy-Item -LiteralPath $probeDll, $candidate -Destination "$bep\plugins"
        Copy-Item -LiteralPath $patcherDll -Destination "$bep\patchers"
        # Both private save roots are empty; the formal backup is not a gameplay input.
        [IO.File]::WriteAllText((Join-Path $runtime 'generation-probe-owned.txt'), $run)
        [IO.File]::WriteAllText("$bep\config\com.local.etg.multiplayer.cfg",
            "[Network]`r`nSendRateHz = 60`r`nShadowPlayerGuns = true`r`n")

        $idx = if ($role -eq 'A') { 0 } else { 1 }
        $posY = if ($role -eq 'A') { 0 } else { 540 }
        $arguments = @(
            '--doorstop-enable', 'true',
            '--doorstop-target', "`"$bep\core\BepInEx.Preloader.dll`"",
            '-popupwindow', '-windowed', '-screen-width', '960', '-screen-height', '540', '-screen-fullscreen', '0',
            '-etgm-window', '960x540', '-etgm-pos', "0,$posY",
            '-etgm-listen', "$($BasePort + $idx)", '-etgm-tag', $role,
            '-etgm-matrix-root', "`"$run`"", '-etgm-godmode', 'false',
            '-etgm-client-id', ('00000000-0000-0000-0000-{0:d12}' -f ($idx + 1)),
            '-logFile', "`"$runtime\player.log`""
        )
        if ($role -eq 'A') { $arguments += '-etgm-autohost' }
        else { $arguments += @('-etgm-connect', "127.0.0.1:$BasePort") }

        $proc = Start-Process -FilePath $exe -WorkingDirectory $runtime -ArgumentList $arguments -WindowStyle Normal -PassThru
        $owners.Add([pscustomobject]@{role=$role; process=$proc; pid=$proc.Id; start=$proc.StartTime; runtime=$runtime; executable=$exe})

        if ($role -eq 'A') {
            $staggerDeadline = (Get-Date).AddSeconds(90)
            $staggerFile = Join-Path $runtime 'matrix-events.tsv'
            $readySeen = $false
            while ((Get-Date) -lt $staggerDeadline) {
                $fixtureError = Join-Path $runtime 'fixture-error.txt'
                if (Test-Path -LiteralPath $fixtureError) { throw ('Matrix error in A: ' + [IO.File]::ReadAllText($fixtureError)) }
                if ($proc.HasExited) { throw "Host A exited prematurely with code $($proc.ExitCode)." }
                if (Test-Path -LiteralPath $staggerFile) {
                    try {
                        $s = [IO.File]::Open($staggerFile, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
                        $r = [IO.StreamReader]::new($s)
                        try { $txt = $r.ReadToEnd() } finally { $r.Dispose() }
                        if ($txt -match '\tready\tnative player') { $readySeen = $true; break }
                    } catch [System.IO.IOException] { }
                }
                Start-Sleep -Milliseconds 250
            }
            if (-not $readySeen) { throw 'Timed out waiting for Host A native player readiness.' }
        }
    }

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while (@($owners | Where-Object { -not $_.process.HasExited }).Count) {
        if ((Get-Date) -gt $deadline) { throw "Dual-instance matrix timed out after ${TimeoutSeconds}s." }
        $placed = Join-Path $run 'windows-positioned.ok'
        if (-not (Test-Path -LiteralPath $placed) -and (Test-Path -LiteralPath (Join-Path $run 'A-window-ready.ok')) -and
            (Test-Path -LiteralPath (Join-Path $run 'B-window-ready.ok'))) {
            foreach ($owner in $owners) {
                $null = Set-MatrixOwnedWindow $owner
                if ((Get-Content -LiteralPath (Join-Path $owner.runtime 'muted-pid.txt') -Raw).Trim() -ne [string]$owner.pid) {
                    throw "Missing owned process mute on $($owner.role)."
                }
            }
            [IO.File]::WriteAllText($placed, $runId)
        }
        foreach ($o in $owners) {
            $o.process.Refresh()
            $errFile = Join-Path $o.runtime 'fixture-error.txt'
            if (Test-Path -LiteralPath $errFile) {
                throw ("Matrix error in $($o.role): " + [IO.File]::ReadAllText($errFile))
            }
            $hb = Join-Path $o.runtime 'frame-heartbeat.txt'
            if (-not $o.process.HasExited -and (Test-Path -LiteralPath $hb) -and
                ((Get-Date).ToUniversalTime() - (Get-Item -LiteralPath $hb).LastWriteTimeUtc).TotalSeconds -gt 35) {
                throw "Frame heartbeat stalled on $($o.role)."
            }
        }
        Start-Sleep -Milliseconds 500
    }

    foreach ($o in $owners) {
        if ($o.process.ExitCode -ne 0) { throw "Process $($o.role) exited with code $($o.process.ExitCode)." }
    }
    $roles = [ordered]@{}
    $expectedWindows = if ($CharacterMode -eq 'Combat' -or $stockCombat) { @('stock-ak-A','stock-ak-B') } elseif ($ExternalGuns) { @('safe-A','relay-A','safe-B','relay-B') } else {
        @('gun-15','gun-51','gun-331','gun-60','gun-107','gun-21','gun-169','gun-39','gun-196','gun-417',
            'wave1-bulletkin','wave2-redshotgun','wave3-bulletking-storm')
    }
    foreach ($o in $owners) {
        $sumPath = Join-Path $o.runtime 'summary.json'
        $sum = Get-Content -LiteralPath $sumPath -Raw | ConvertFrom-Json
        if ($visual) {
            if ($sum.status -notin 'PASS','FAIL' -or $sum.role -ne $o.role -or $sum.frameCount -ne 0 -or
                -not (Test-Path -LiteralPath (Join-Path $o.runtime 'window.json'))) { throw "Incomplete visual run on $($o.role)." }
            $stages = [ordered]@{}
            foreach ($stage in 'first','swap','restore') {
                $stages[$stage] = Get-Content -Raw -LiteralPath (Join-Path $o.runtime "character-$stage.json") | ConvertFrom-Json
            }
            $roles[$o.role] = [ordered]@{status=$sum.status; exceptions=$sum.runtimeExceptionCount; stages=$stages}
            $scenes = @('character-first','character-swap','character-restore')
        } elseif ($shotVisual) {
            $scenes = @('item-A','hint-A','beam-A','item-B','hint-B','beam-B')
            if ($sum.status -notin 'PASS','FAIL' -or $sum.role -ne $o.role -or $sum.frameCount -ne 0 -or
                ($sum.weapons.stage -join ',') -ne ($scenes -join ',') -or
                -not (Test-Path -LiteralPath (Join-Path $o.runtime 'window.json'))) { throw "Incomplete shot observations on $($o.role)." }
            $roles[$o.role] = [ordered]@{status=$sum.status; exceptions=$sum.runtimeExceptionCount; stages=$sum.weapons}
        } elseif ($MenuInput) {
            if ($sum.status -ne 'PASS' -or $sum.role -ne $o.role -or $sum.runtimeExceptionCount -ne 0 -or
                -not (Test-Path -LiteralPath (Join-Path $o.runtime 'window.json'))) { throw "Incomplete or failed summary on $($o.role)." }
            $roles[$o.role] = [ordered]@{status=$sum.status; exceptions=$sum.runtimeExceptionCount
                floorLayout=(Get-Content -LiteralPath (Join-Path $run "$($o.role)-layout.txt") -Raw).Trim()}
            $scenes = @('map','map-back','pause','pause-back','book','book-back','game-back','fire')
        } else {
            if ($sum.status -ne 'PASS' -or $sum.role -ne $o.role -or $sum.runtimeExceptionCount -ne 0 -or
                $sum.frameCount -le 0 -or $sum.frameP50Ms -le 0 -or $sum.frameP95Ms -lt $sum.frameP50Ms -or
                ($sum.frameWindows.label -join ',') -ne ($expectedWindows -join ',') -or
                @($sum.frameWindows | Where-Object { $_.count -le 0 -or $_.p50Ms -le 0 -or $_.p95Ms -lt $_.p50Ms }).Count -or
                -not (Test-Path -LiteralPath (Join-Path $o.runtime 'window.json'))) { throw "Incomplete or failed summary on $($o.role)." }
            $roles[$o.role] = [ordered]@{count=$sum.frameCount; p50Ms=$sum.frameP50Ms; p95Ms=$sum.frameP95Ms; windows=$sum.frameWindows
                floorLayout=(Get-Content -LiteralPath (Join-Path $run "$($o.role)-layout.txt") -Raw).Trim()
                slotLayout=$(if ($ExternalGuns) { Get-Content -LiteralPath (Join-Path $run "$($o.role)-synthetic-layout.tsv") })}
            $scenes = if ($CharacterMode -eq 'Combat' -or $stockCombat) { @('stock-ak-A','stock-ak-B') } elseif ($ExternalGuns) { @('safe-A','relay-A','safe-B','relay-B') } else { @('disintegrator','blackhole','boss-storm') }
        }
        foreach ($scene in $scenes) {
            $path = Join-Path $o.runtime "shot-$scene-$($o.role).png"
            $bmp = [Drawing.Bitmap]::new($path)
            try {
                if ($bmp.Width -ne 960 -or $bmp.Height -ne 540) { throw "Wrong image size: $path" }
                $colors = [Collections.Generic.HashSet[int]]::new()
                $bgArgb = $bmp.GetPixel(10, 10).ToArgb()
                $nonBg = 0; $minLuma = 255; $maxLuma = 0
                for ($x=10; $x -lt $bmp.Width; $x+=11) {
                    for ($y=10; $y -lt $bmp.Height; $y+=11) {
                        $px = $bmp.GetPixel($x, $y)
                        $argb = $px.ToArgb()
                        [void]$colors.Add($argb)
                        if ($argb -ne $bgArgb) { $nonBg++ }
                        $luma = [int](($px.R * 299 + $px.G * 587 + $px.B * 114) / 1000)
                        if ($luma -lt $minLuma) { $minLuma = $luma }
                        if ($luma -gt $maxLuma) { $maxLuma = $luma }
                    }
                }
                # Crisp monochrome UI (e.g. B&W pause menu after closing Ammonomicon) can have <8
                # distinct ARGB values; accept high-contrast non-uniform frames while rejecting blanks.
                $monochromeUi = ($colors.Count -ge 2) -and (($maxLuma - $minLuma) -ge 32) -and ($nonBg -ge 20)
                if ($colors.Count -lt 8 -and -not $monochromeUi) { throw "Blank or near-solid image: $path" }
            } finally { $bmp.Dispose() }
        }
    }
} finally {
    $protectionFailures = @()
    foreach ($o in $owners) {
        $stop = Stop-ProbeOwnedProcess -Process $o.process -StartedAt $o.start -Executable $o.executable
        if ($stop) { $protectionFailures += "Owned process $($o.role): $stop" }
        $o.process.Dispose()
    }
    try {
        if ($formalFiles.Count) {
            $after = @(Get-MatrixInstallation)
            $after | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'installation-after.json')
            if (Compare-Object $formalFiles $after -Property relative,sha256) { $protectionFailures += 'Formal installation changed' }
        }
        if ($null -ne $saveBefore) {
            $raw = Get-ProbeSaveAudit -Directory $formal -Before $saveBefore
            $raw | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'save-after-full.json')
            $save = Get-ProbeSaveAudit -Directory $formal -Before $saveBefore -ExcludeRelative @('Analytics')
            $save | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'save-after-game.json')
            if ($raw.failureStage -or $save.failures.Count) { $protectionFailures += 'Formal save audit failed or non-Analytics changes observed' }
            # Retain the protected backup until the independent audit and visual inspection finish.
        }
    } finally {
        if ($locked) { $mutex.ReleaseMutex() }
        $mutex.Dispose()
    }
    if ($protectionFailures.Count) { throw ($protectionFailures -join '; ') }
}
if ($MenuInput) {
    Write-Output "MENU_STAGES_OBSERVED $run (inspect both roles' screenshots before any visual conclusion)"
    return
}
if ($visual) {
    $failed = [Collections.Generic.List[string]]::new()
    foreach ($role in 'A','B') {
        $receiver = $roles[$role]
        if ($receiver.status -ne 'PASS' -or $receiver.exceptions -ne 0) { $failed.Add("$role status=$($receiver.status) exceptions=$($receiver.exceptions)") }
        $sender = $roles[$(if ($role -eq 'A') { 'B' } else { 'A' })]
        foreach ($stage in 'first','swap','restore') {
            $seen = $receiver.stages[$stage]
            $sent = $sender.stages[$stage]
            # Exact identity-packet sequence, not a time/sequence sampling window. An old accepted
            # Convict cursor cannot stand in for either advertised custom identity or its restore.
            $pair = $sent.localIdentity -eq $seen.expectedRemote -and $seen.acceptedIdentity -eq $seen.expectedRemote -and
                $seen.acceptedSequence -gt 0 -and $seen.acceptedSequence -in $sent.builtSequences
            $seen | Add-Member -NotePropertyName matchedSourcePacket -NotePropertyValue $pair
            if (-not $seen.passed -or -not $pair) { $failed.Add("$role/$stage observations=$($seen.passed) matchedPacket=$pair") }
        }
    }
    $status = if ($failed.Count) { 'FAIL' } else { 'PASS' }
    [ordered]@{runId=$runId; seed=$Seed; scenario=$scenario; status=$status; failures=$failed; roles=$roles} |
        ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'character-report.json')
    if ($failed.Count) { throw "Character visual FAIL (evidence retained in $run): $($failed -join '; ')" }
    Write-Output "MATRIX_RUN_COMPLETE $run"
    return
}
if ($shotVisual) {
    $failed = @('A','B' | Where-Object { $roles[$_].status -ne 'PASS' -or $roles[$_].exceptions -ne 0 -or $false -in $roles[$_].stages.pass })
    [ordered]@{runId=$runId; scenario=$scenario; seed=$Seed; pairing='STRICT owner/id/source packet sequence; no WINDOW';
        unmeasured='No-sprite source; exact third-party art, pixel parity, damage attribution, non-stock beams, terminal latency, public Steam and four endpoints.'
        failedRoles=$failed; roles=$roles} | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $run 'shot-report.json')
    if ($failed.Count) { throw "Shot visual failed on $($failed -join ','); see shot-report.json, matrix-events.tsv and individual PNGs in $run" }
    Write-Output "MATRIX_RUN_COMPLETE $run"
    return
}
$report = [ordered]@{runId=$runId; seed=$Seed; scenario=$scenario; framePlan=$framePlan
    method='Stopwatch ms between consecutive LateUpdate callbacks in fixed synchronized scene windows; nearest-rank, pooled per role (not mean of percentiles). Excludes startup, admission, equip and between-scene waits.'
    comparisonScope='Compare A host to A and B client to B only, under the same scenario/seed/layout/plan. Shooter and observer swap by window; their absolute times are not interchangeable. Shot Visual has no performance sample.'
    roles=$roles}
if ($CompareTo) {
    $delta = [ordered]@{}
    foreach ($role in 'A','B') {
        $before = $baseline.roles.$role
        $now = $roles[$role]
        if ($before.floorLayout -ne $now.floorLayout -or ($before.slotLayout -join ',') -ne ($now.slotLayout -join ',') -or
            ($before.windows.label -join ',') -ne ($now.windows.label -join ',') -or ($before.windows.seconds -join ',') -ne ($now.windows.seconds -join ',')) {
            throw "Cannot compare different floor, registered slots or frame windows on $role."
        }
        $delta[$role] = [ordered]@{baselineCount=$before.count; candidateCount=$now.count
            baselineP50Ms=$before.p50Ms; candidateP50Ms=$now.p50Ms; deltaP50Ms=[Math]::Round($now.p50Ms-$before.p50Ms,2)
            baselineP95Ms=$before.p95Ms; candidateP95Ms=$now.p95Ms; deltaP95Ms=[Math]::Round($now.p95Ms-$before.p95Ms,2)}
    }
    $report.comparison = [ordered]@{baselineRun=$baseline.runId; candidateMinusBaseline=$delta}
}
$report | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $run 'frame-report.json')
Write-Output "MATRIX_RUN_COMPLETE $run"
