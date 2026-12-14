#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(
    (Join-Path $project 'src\EtgMultiplayerDifficultyRules.cs')
    (Join-Path $project 'src\EtgMultiplayerDifficultyBoss.cs')
    (Join-Path $project 'src\EtgMultiplayerDifficultyBossF1To3.cs')
    (Join-Path $project 'src\EtgMultiplayerDifficultyBossF4To6.cs')
    (Join-Path $PSScriptRoot 'DifficultyBossF4To6Tests.cs')
)
$out = Join-Path $project ('build\DifficultyBossF4To6-' + [guid]::NewGuid())
$null = New-Item -ItemType Directory -Path $out
$exe = Join-Path $out 'DifficultyBossF4To6Tests.exe'
try {
    & $csc /nologo /codepage:65001 /langversion:5 /define:ETGM_DIFFICULTY_OFFLINE_TEST /target:exe "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_BOSS_F4_F6 compilation failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_BOSS_F4_F6 tests failed.' }
}
finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
    [IO.Directory]::Delete($out)
}
