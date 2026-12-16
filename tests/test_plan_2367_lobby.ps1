#requires -Version 7.0
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project 'build\test_plan_2367_lobby'
$null = New-Item -ItemType Directory -Force -Path $out
$exe = Join-Path $out 'DifficultyLobbyTests.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyRules.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyWire.cs')
    (Join-Path $PSScriptRoot 'DifficultyLobbyTests.cs')
)
& $csc /nologo /codepage:65001 /langversion:5 /target:exe "/out:$exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_LOBBY compilation failed.' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_LOBBY tests failed.' }
