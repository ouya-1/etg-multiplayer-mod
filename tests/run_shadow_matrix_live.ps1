#requires -Version 7.0
param(
    [int]$TimeoutSeconds = 240,
    [int]$BasePort = 19377,
    [int]$Seed = 17317
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$build = Join-Path $project 'build'
$candidate = Join-Path $build 'EtgMultiplayerMod.dll'
if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
    throw "Missing built candidate: $candidate. Run build_and_run.ps1 -BuildOnly first."
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) {
    throw 'An EtG process is already running; close it before running dual-instance test.'
}

. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')

$runId = 'shadow-matrix-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
$run = Join-Path $build $runId
$compiled = Join-Path $run 'compiled'
$inputs = Join-Path $run 'inputs'
$formal = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$formalFiles = @()
$owners = [Collections.Generic.List[object]]::new()
$mutex = [Threading.Mutex]::new($false, 'Local\EtgmGenerationProbe')
$locked = $false
$saveBefore = $null

function Get-FileSha256([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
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

    foreach ($relative in @('EtG.exe','steam_appid.txt','doorstop_config.ini',
        'BepInEx\plugins\EtgMultiplayerMod.dll','BepInEx\config\com.local.etg.multiplayer.cfg')) {
        $path = Join-Path $game $relative
        if (Test-Path -LiteralPath $path) {
            $formalFiles += [ordered]@{path=$path; sha256=(Get-FileSha256 $path)}
        }
    }

    $requestJson = [ordered]@{runId=$runId; seed=$Seed} | ConvertTo-Json
    [IO.File]::WriteAllText((Join-Path $run 'matrix-request.json'), $requestJson, [Text.UTF8Encoding]::new($false))

    foreach ($name in @('ShadowMatrixProbe.cs','ProbePlatformIsolation.cs','ProbePlatformPolicy.cs',
        'ProbeSaveIsolationPatcher.cs','ProbePlatformIsolationPatcher.cs')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $inputs $name)
    }

    $managed = Join-Path $game 'EtG_Data\Managed'
    $references = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
        'Assembly-CSharp-firstpass.dll','PlayMaker.dll','UnityEngine.dll','UnityEngine.CoreModule.dll',
        'UnityEngine.PhysicsModule.dll','UnityEngine.Physics2DModule.dll','UnityEngine.AnimationModule.dll',
        'UnityEngine.ParticleSystemModule.dll','UnityEngine.JSONSerializeModule.dll',
        'UnityEngine.ScreenCaptureModule.dll') | ForEach-Object { Join-Path $managed $_ }
    $references += @((Join-Path $game 'BepInEx\core\BepInEx.dll'), (Join-Path $game 'BepInEx\core\0Harmony.dll'))

    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $probeDll = Join-Path $compiled 'ShadowMatrixProbe.dll'
    $probeArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5',
        '-target:library',"-out:$probeDll")
    $probeArgs += @('ShadowMatrixProbe.cs','ProbePlatformIsolation.cs','ProbePlatformPolicy.cs') |
        ForEach-Object { Join-Path $inputs $_ }
    $probeArgs += $references | ForEach-Object { "-r:$_" }
    $compileOut = @(& $compiler @probeArgs 2>&1)
    $compileOut | Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8NoBOM
    if ($LASTEXITCODE -ne 0) { throw ("ShadowMatrixProbe compile failed:`n" + ($compileOut -join "`n")) }

    $patcherDll = Join-Path $compiled 'ProbeEarlyIsolation.dll'
    $patcherArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5',
        '-target:library',"-out:$patcherDll","-r:$managed\mscorlib.dll","-r:$managed\System.dll",
        "-r:$managed\System.Core.dll","-r:$game\BepInEx\core\Mono.Cecil.dll")
    $patcherArgs += @('ProbeSaveIsolationPatcher.cs','ProbePlatformIsolationPatcher.cs','ProbePlatformPolicy.cs') |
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
        foreach ($file in Get-ChildItem -LiteralPath $formal -Filter 'Slot*' -File -ErrorAction SilentlyContinue) {
            if ($role -eq 'A' -and $file.Extension -ne '.options') {
                Copy-Item -LiteralPath $file.FullName -Destination "$runtime\save"
            }
        }
        [IO.File]::WriteAllText((Join-Path $runtime 'generation-probe-owned.txt'), $run)
        [IO.File]::WriteAllText("$bep\config\com.local.etg.multiplayer.cfg",
            "[Network]`r`nSendRateHz = 60`r`nShadowPlayerGuns = true`r`n")

        $idx = if ($role -eq 'A') { 0 } else { 1 }
        $posY = if ($role -eq 'A') { 0 } else { 540 }
        $arguments = @(
            '--doorstop-enable', 'true',
            '--doorstop-target', "`"$bep\core\BepInEx.Preloader.dll`"",
            '-windowed', '-screen-width', '960', '-screen-height', '540', '-screen-fullscreen', '0',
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
    Write-Output "MATRIX_RUN_COMPLETE $run"
    foreach ($o in $owners) {
        $sumPath = Join-Path $o.runtime 'summary.json'
        Write-Output "=== $($o.role) summary ==="
        if (Test-Path -LiteralPath $sumPath) { Get-Content -LiteralPath $sumPath -Raw }
        else { Write-Output 'MISSING summary.json' }
    }
} finally {
    foreach ($o in $owners) {
        try { $null = Stop-ProbeOwnedProcess -Process $o.process -StartedAt $o.start -Executable $o.executable } catch { }
        try { $o.process.Dispose() } catch { }
    }
    foreach ($row in $formalFiles) {
        if ((Get-FileSha256 $row.path) -cne $row.sha256) {
            Write-Warning "Formal file hash changed: $($row.path)"
        }
    }
    if ($null -ne $saveBefore) {
        $audit = Get-ProbeSaveAudit -Directory $formal -Before $saveBefore -ExcludeRelative @('Analytics') -ExcludedReason 'unity-analytics-non-save'
        if ($audit.failures.Count) {
            Write-Warning ("Formal save modified: " + ($audit.failures -join '; '))
        } else {
            Remove-Item -LiteralPath (Join-Path $run 'formal-save-backup') -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
    if ($locked) { try { $mutex.ReleaseMutex() } catch { } }
    $mutex.Dispose()
}
