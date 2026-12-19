#requires -Version 7.0
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-scaling-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Force -Path $out
$exe = Join-Path $out 'DifficultyScalingTests.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyRules.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyScaling.cs')
    (Join-Path $PSScriptRoot 'DifficultyScalingTests.cs')
)
& $csc /nologo /codepage:65001 /langversion:5 /define:ETGM_DIFFICULTY_OFFLINE_TEST /target:exe "/out:$exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_SCALING compilation failed.' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_SCALING tests failed.' }

# Ignore comments, but keep quoted method names so Harmony registrations are checked too.
$enemy = (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerEnemyStatus.cs')) -replace '(?s)/\*.*?\*/|//[^\r\n]*', ''
if ($enemy -match '\b(FourPlayerTopology|EnemyHealthFourPlayerPostfix|BossDpsCapFourPlayerPostfix)\b|__result\s*\*=\s*1\.50*f|bossDpsCap\s*\*\s*2(?:\.0+)?f') {
    throw 'DIFFICULTY_SCALING legacy four-player HP/DPS override remains in EnemyStatus.'
}
$jammed = (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerJammed.cs')) -replace '(?s)/\*.*?\*/|//[^\r\n]*', ''
if ($jammed -match '\bGetTotalCurse\b') {
    throw 'DIFFICULTY_SCALING Jammed must not hook or change GetTotalCurse.'
}
$decision = [regex]::Match($jammed, '(?ms)^(?<indent>[ \t]*)private bool JammedDecide\b.*?^\k<indent>\}').Value
if ($decision -notmatch '\bComputeEffectiveJamChance\s*\(') {
    throw 'DIFFICULTY_SCALING JammedDecide must use ComputeEffectiveJamChance.'
}
Write-Output 'DIFFICULTY_SCALING static checks passed.'
