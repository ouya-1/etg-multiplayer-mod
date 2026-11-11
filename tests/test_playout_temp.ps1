$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-playout-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $PID)
Write-Output "PLAYOUT output=$out (TEMP only; retains result.log)"
$null = New-Item -ItemType Directory -Path $out
$exe = Join-Path $out 'playout.exe'
$null = Start-Transcript -LiteralPath (Join-Path $out 'result.log')
try {
    # Compile the candidate's real product sources, not a copied model or a prebuilt assembly.
    $inputs = @('src/EtgMultiplayerPlayout.cs', 'src/EtgMultiplayerSampleHistory.cs', 'tests/PlayoutTests.cs')
    Write-Output "PLAYOUT candidate=$root"
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 -codepage:65001 -utf8output `
        -main:EtgMultiplayer.PlayoutTests "-out:$exe" @($inputs | ForEach-Object { Join-Path $root $_ })
    $compileExit = $LASTEXITCODE
    Write-Output "PLAYOUT compileExit=$compileExit"
    if ($compileExit -ne 0) { throw 'Playout test compile failed' }
    & $exe
    $testExit = $LASTEXITCODE
    Write-Output "PLAYOUT testExit=$testExit"
    if ($testExit -ne 0) { throw 'Playout tests failed' }

    # Keep the existing wiring checks without writing hashes or repository-local build output.
    $mod = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerMod.cs'))
    $session = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerSession.cs'))
    if (([regex]::Matches($session, 'FeedPlayout\(player, data, position, poseSeq, sourceTick, arrivalTime, (true|false)\)')).Count -ne 2) {
        throw 'Playout not fed from both enveloped pose branches'
    }
    if (-not $session.Contains('player.playoutHistory.Clear();') -or -not $session.Contains('player.playoutClock.Reset();')) {
        throw 'Playout state not reset with the pose spatial state'
    }
    if (-not $mod.Contains('p.playoutHistory.Sample(p.playoutClock.RenderTime(Time.unscaledTime)')) {
        throw 'Ghost drive does not render from the playout timeline'
    }
    if ($mod -match 'p\.(clipIndex|clipFrame)\b[^;]*clips\[') { throw 'DriveGhostAnimation still reads the latest-sample clip' }
    Write-Output "PLAYOUT PASS wiringChecks=4 (offline; native Unity not run)"
} catch {
    Write-Output "PLAYOUT FAILED: $_"
    throw
} finally {
    # The synchronous compiler/test process has exited; remove only this run's generated executable.
    if (Test-Path -LiteralPath $exe) {
        Remove-Item -LiteralPath $exe -Confirm:$false
        Write-Output "PLAYOUT cleanup: removed $exe; retained result.log"
    }
    $null = Stop-Transcript
}
