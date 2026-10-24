#Requires -Version 7.0
# Offline csc compile gate for the named Boss fixture driver (issue 85).
# Compiles the observer + a harness-API stub against the real Managed references
# (same reference set tests/run_real_play_probe.ps1 uses), so a driver that cannot
# compile never reaches a native window again.
param([string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path, [switch]$Json, [string]$Out = '')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Root).Path
$fixture = $PSScriptRoot
$game = $null
$probe = $root
for ($i = 0; $i -lt 6 -and $probe; $i++) {
    if (Test-Path -LiteralPath (Join-Path $probe 'EtG_Data')) { $game = $probe; break }
    $probe = Split-Path -Parent $probe
}
if (-not $game) { throw 'Cannot locate the game root (EtG_Data) above this repository.' }
$managed = Join-Path $game 'EtG_Data'
$managed = Join-Path $managed 'Managed'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
if ($Out) { $work = [IO.Path]::GetFullPath($Out) } else { $work = Join-Path $root ('build/lane-85-a2/offline-gates/compile-gate-' + $stamp) }
if (Test-Path -LiteralPath $work) { throw 'Compile gate work directory must be fresh.' }
$null = New-Item -ItemType Directory -Path $work
$observer = Join-Path $fixture 'RealPlayBossPresentationBashellisk.cs'
$stub = Join-Path $fixture 'compile-gate-harness-api.cs.txt'
Copy-Item -LiteralPath $observer -Destination (Join-Path $work 'RealPlayNamedBossFixture.cs')
Copy-Item -LiteralPath $stub -Destination (Join-Path $work 'HarnessApiStub.cs')
$dll = Join-Path $work 'fixture-observer-gate.dll'
$refNames = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','PlayMaker.dll',
    'UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.PhysicsModule.dll','UnityEngine.Physics2DModule.dll','UnityEngine.AnimationModule.dll',
    'UnityEngine.ScreenCaptureModule.dll','UnityEngine.JSONSerializeModule.dll','UnityEngine.ParticleSystemModule.dll',
    'UnityEngine.IMGUIModule.dll','UnityEngine.TextRenderingModule.dll')
$missing = @($refNames | Where-Object { -not (Test-Path -LiteralPath (Join-Path $managed $_)) })
$refs = @($refNames | ForEach-Object { '-r:' + (Join-Path $managed $_) })
$bepInEx = Join-Path $game 'BepInEx'
$bepInExCore = Join-Path $bepInEx 'core'
$refs += @(('-r:' + (Join-Path $bepInExCore 'BepInEx.dll')), ('-r:' + (Join-Path $bepInExCore '0Harmony.dll')))
# Same compiler and language level the real runner uses for the named fixture: C# 5, explicit stdlib.
$cscArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5','-target:library', ('-out:' + $dll)) + $refs + @((Join-Path $work 'HarnessApiStub.cs'), (Join-Path $work 'RealPlayNamedBossFixture.cs'))
$output = ''
if ($missing.Count -eq 0 -and (Test-Path -LiteralPath $csc)) {
    $output = (& $csc @cscArgs 2>&1 | Out-String)
    $exit = $LASTEXITCODE
} else {
    $exit = 127
    $output = 'csc or references missing: ' + (($missing + @($csc)) -join ',')
}
$errorLines = @([regex]::Matches($output, '(?m)^.*error CS\d+.*$') | ForEach-Object { $_.Value.Trim() })
$status = 'FAIL'
if ($exit -eq 0 -and $errorLines.Count -eq 0) { $status = 'PASS' }
$dllBytes = 0
$dllSha = $null
if (Test-Path -LiteralPath $dll) {
    $dllBytes = (Get-Item -LiteralPath $dll).Length
    $dllSha = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
}
$result = [ordered]@{
    schema = 1
    gate = 'driver-compile'
    status = $status
    csc = $csc
    exitCode = $exit
    errorCS = $errorLines.Count
    errors = $errorLines
    workDirectory = $work
    dll = $dll
    dllBytes = $dllBytes
    dllSha256 = $dllSha
    builtAt = (Get-Date -Format 'o')
    referenceCount = $refs.Count
    nativeExecution = $false
    command = ($csc + ' ' + ($cscArgs -join ' '))
}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $work 'compile-gate.json') -Encoding utf8NoBOM
if (-not $Json) { [pscustomobject]$result | ConvertTo-Json -Depth 5 }
if ($status -ne 'PASS') { Write-Output $output; exit 1 }
exit 0
