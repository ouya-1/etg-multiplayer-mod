$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/system-clock-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$hashes = @{}
foreach ($path in @('src/EtgMultiplayerClock.cs','src/EtgMultiplayerHudCorner.cs','src/EtgMultiplayerMod.cs',
    'tests/SystemClockTests.cs','tests/RealPlayClock.cs','tests/ProbeClockTests.cs',
    'tests/RealPlayProbe.cs','tests/test_system_clock.ps1')) {
    $name = Split-Path -Leaf $path
    Copy-Item -LiteralPath (Join-Path $root $path) -Destination (Join-Path $out $name)
    $hashes[$path] = (Get-FileHash -LiteralPath (Join-Path $out $name)).Hash
}
$hashes | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'clock.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 `
    -main:EtgMultiplayer.EtgMultiplayerPlugin "-out:$exe" `
    (Join-Path $out 'EtgMultiplayerClock.cs') (Join-Path $out 'EtgMultiplayerHudCorner.cs') `
    (Join-Path $out 'SystemClockTests.cs') `
    (Join-Path $out 'RealPlayClock.cs') (Join-Path $out 'ProbeClockTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'System clock test compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'System clock tests failed' }
$mod = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerMod.cs'))
$probe = [IO.File]::ReadAllText((Join-Path $out 'RealPlayProbe.cs'))
if ($mod -notmatch 'private void OnGUI\(\)\s*\{\s*DrawSystemClock\(\);') {
    throw 'Ordinary clock not wired before panel-only return'
}
# CloseProbeLogs 自 d430a921（2026-10-15，#259/#248c）起先关弹道/混合/出生组 trace，再 StopProbeClock；
# 这里只要求释放仍在 CloseProbeLogs 方法体内（到下一个方法声明之前），不再要求它是第一句。
$close = [regex]::Match($probe, 'private void CloseProbeLogs\(\)\s*\{(?<body>[\s\S]*?)
    (?:private|public|internal) ')
if (-not $probe.Contains('probeClockInitialized = true;') -or
    $probe.Contains('ordinaryClock.SetValue') -or
    -not $close.Success -or -not $close.Groups['body'].Value.Contains('StopProbeClock();')) {
    throw 'Probe clock initialization or release not wired'
}
[ordered]@{passed=$true; nativeUnityExecution=$false; checks=16; wiringChecks=2} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "SYSTEM-CLOCK PASS $out (offline; visual validation pending)"
