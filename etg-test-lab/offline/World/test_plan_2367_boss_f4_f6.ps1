#requires -Version 7.0
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$project = (Join-Path $PSScriptRoot '../../..')
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyRules.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyBoss.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyBossF1To3.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyBossF4To6.cs')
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
