#requires -Version 7.0
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyRules.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyBoss.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyBossF1To3.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyBossSecret.cs')
    (Join-Path $PSScriptRoot 'DifficultyBossSecretTests.cs')
)
$out = Join-Path ([IO.Path]::GetTempPath()) ('DifficultyBossSecret-' + [guid]::NewGuid())
if ($out.StartsWith($project + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Set TEMP and TMP to a directory outside the repository.'
}
$originalTemp, $originalTmp = $env:TEMP, $env:TMP
$null = New-Item -ItemType Directory -Path $out
try {
    $env:TEMP = $env:TMP = $out
    $exe = Join-Path $out 'DifficultyBossSecretTests.exe'
    & $csc /nologo /codepage:65001 /langversion:5 /define:ETGM_DIFFICULTY_OFFLINE_TEST /target:exe "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_BOSS_SECRET compilation failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_BOSS_SECRET tests failed.' }
}
finally {
    $env:TEMP = $originalTemp
    $env:TMP = $originalTmp
    Remove-Item -LiteralPath $out -Recurse -Force
}
