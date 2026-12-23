#requires -Version 7.0
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$project = (Get-Item -LiteralPath (Join-Path $PSScriptRoot '../../..')).FullName
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyRules.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyBoss.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyBossF1To3.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyBossF4To6.cs')
    (Join-Path $PSScriptRoot 'DifficultyBossF4To6Tests.cs')
)
$temp = [IO.DirectoryInfo]::new([IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()))
if ($temp.FullName.StartsWith('\\')) { throw 'A local TEMP is required.' }
for ($dir = $temp; $dir; $dir = $dir.Parent) {
    if (!$dir.Exists -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $dir.FullName -eq $project) {
        throw 'TEMP must be an existing directory outside the repository, with no reparse-point ancestors.'
    }
}
$out = Join-Path $temp.FullName ('DifficultyBossF4To6-' + [guid]::NewGuid().ToString('N'))
$exe = Join-Path $out 'DifficultyBossF4To6Tests.exe'
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
$null = New-Item -ItemType Directory -Path $out
try {
    $env:TEMP = $env:TMP = $out
    & $csc /nologo /noconfig /codepage:65001 /langversion:5 /define:ETGM_DIFFICULTY_OFFLINE_TEST /target:exe "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_BOSS_F4_F6 compilation failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_BOSS_F4_F6 tests failed.' }
}
finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
    [IO.Directory]::Delete($out)
}
