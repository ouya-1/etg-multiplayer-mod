$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/music-trace-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$hashes = @{}
foreach ($path in @('tests/RealPlayMusicTrace.cs','tests/MusicTraceTests.cs',
    'tests/RealPlayProbe.cs','tests/run_real_play_probe.ps1','tests/test_music_trace.ps1')) {
    $snapshot = Join-Path $out (Split-Path -Leaf $path)
    Copy-Item -LiteralPath (Join-Path $root $path) -Destination $snapshot
    $hashes[$path] = (Get-FileHash -LiteralPath $snapshot).Hash
}
$core = Join-Path (Split-Path -Parent $root) 'BepInEx/core'
foreach ($file in Get-ChildItem -LiteralPath $core -Filter '*.dll') {
    Copy-Item -LiteralPath $file.FullName -Destination $out
    $hashes[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName).Hash
}
$hashes | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'MusicTraceTests.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 `
    "-r:$out/0Harmony.dll" "-out:$exe" `
    (Join-Path $out 'RealPlayMusicTrace.cs') (Join-Path $out 'MusicTraceTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Music trace compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'Music trace regression failed' }
$probe = [IO.File]::ReadAllText((Join-Path $out 'RealPlayProbe.cs'))
if (-not $probe.Contains('InstallProbeMusicTrace(observation);')) { throw 'Missing trace installation' }
Write-Output "MUSIC-TRACE PASS $out"
