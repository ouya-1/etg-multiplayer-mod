$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/playout-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$inputs = @('src/EtgMultiplayerPlayout.cs', 'src/EtgMultiplayerSampleHistory.cs', 'tests/PlayoutTests.cs')
$hashes = [ordered]@{}
foreach ($path in $inputs + @('src/EtgMultiplayerMod.cs', 'src/EtgMultiplayerSession.cs', 'tests/test_playout.ps1')) {
    $hashes[$path] = (Get-FileHash -LiteralPath (Join-Path $root $path)).Hash
}
$hashes | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'playout.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 -codepage:65001 -utf8output `
    -main:EtgMultiplayer.PlayoutTests "-out:$exe" @($inputs | ForEach-Object { Join-Path $root $_ })
if ($LASTEXITCODE -ne 0) { throw 'Playout test compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'Playout tests failed' }

# Wiring: the product feeds the timeline from the enveloped pose path and renders from it.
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
Remove-Item -LiteralPath $exe
[ordered]@{ passed = $true; nativeUnityExecution = $false; wiringChecks = 4 } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "PLAYOUT PASS $out (offline; native jitter run pending)"
