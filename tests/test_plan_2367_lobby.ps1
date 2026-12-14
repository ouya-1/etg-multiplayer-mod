#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project 'build\test_plan_2367_lobby'
$null = New-Item -ItemType Directory -Force -Path $out
$exe = Join-Path $out 'DifficultyLobbyTests.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(
    (Join-Path $project 'src\EtgMultiplayerDifficultyRules.cs')
    (Join-Path $project 'src\EtgMultiplayerDifficultyWire.cs')
    (Join-Path $PSScriptRoot 'DifficultyLobbyTests.cs')
)
& $csc /nologo /codepage:65001 /langversion:5 /target:exe "/out:$exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_LOBBY compilation failed.' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_LOBBY tests failed.' }
