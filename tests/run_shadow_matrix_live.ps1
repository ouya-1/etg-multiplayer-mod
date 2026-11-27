#requires -Version 7.0
param(
    [int]$TimeoutSeconds = 240,
    [int]$BasePort = 19377,
    [int]$Seed = 17317,
    [string]$GameRoot,
    [string]$CandidateDll,
    [switch]$ExternalGuns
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

$prefix = if ($ExternalGuns) { 'shadow-external-' } else { 'shadow-matrix-' }
$runId = $prefix + (Get-Date -Format 'yyyyMMdd-HHmmss')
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

    $requestJson = [ordered]@{runId=$runId; seed=$Seed} | ConvertTo-Json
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
    if ($ExternalGuns) {
        $extra = Join-Path $inputs 'ShadowMatrixExternalGuns.cs'
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ShadowMatrixExternalGuns.cs') -Destination $extra
        $probeArgs += @('-define:MATRIX_EXTERNAL_GUNS', $extra)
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
    foreach ($o in $owners) {
        $sumPath = Join-Path $o.runtime 'summary.json'
        $sum = Get-Content -LiteralPath $sumPath -Raw | ConvertFrom-Json
        if ($sum.status -ne 'PASS' -or $sum.role -ne $o.role -or $sum.runtimeExceptionCount -ne 0 -or
            (-not $ExternalGuns -and ($sum.frameCount -le 0 -or $sum.frameP50Ms -le 0 -or $sum.frameP95Ms -lt $sum.frameP50Ms)) -or
            -not (Test-Path -LiteralPath (Join-Path $o.runtime 'window.json'))) { throw "Incomplete or failed summary on $($o.role)." }
        $scenes = if ($ExternalGuns) { @('safe-A','relay-A','safe-B','relay-B') } else { @('disintegrator','blackhole','boss-storm') }
        foreach ($scene in $scenes) {
            $path = Join-Path $o.runtime "shot-$scene-$($o.role).png"
            $bmp = [Drawing.Bitmap]::new($path)
            try {
                if ($bmp.Width -ne 960 -or $bmp.Height -ne 540) { throw "Wrong image size: $path" }
                $colors = [Collections.Generic.HashSet[int]]::new()
                for ($x=10; $x -lt $bmp.Width; $x+=31) { for ($y=10; $y -lt $bmp.Height; $y+=29) { [void]$colors.Add($bmp.GetPixel($x,$y).ToArgb()) } }
                if ($colors.Count -lt 8) { throw "Blank or near-solid image: $path" }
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
Write-Output "MATRIX_RUN_COMPLETE $run"
