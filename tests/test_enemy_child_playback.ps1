#requires -Version 7.0
# #369：编译真实播放分支与明确标注的原生契约桩；只验证分支，不声称游戏事件/资源已验收。
param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $project 'build/enemy-child-playback' }
New-Item -ItemType Directory -Force -Path $run | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
$sources = @((Join-Path $project 'src/EtgMultiplayerEnemyChildPlayback.cs'),
    (Join-Path $PSScriptRoot 'EnemyChildPlaybackTests.cs'))
$exe = Join-Path $run 'EnemyChildPlaybackTests.exe'
& $csc /nologo /noconfig /langversion:5 /target:exe ("/out:" + $exe) $sources
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(EnemyChildPlayback)' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'TEST_FAILED(EnemyChildPlayback)' }
Write-Output ('OUTPUT_DIRECTORY=' + $run)
