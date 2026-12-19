#requires -Version 7.0
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-rescue-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Force -Path $out
$exe = Join-Path $out ('DifficultyRescueRewardsTests-' + [guid]::NewGuid() + '.exe')
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyRules.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyRewards.cs')
    (Join-Path $PSScriptRoot '../World/DifficultyRescueRewardsTests.cs')
)
try {
    & $csc /nologo /codepage:65001 /langversion:5 /define:ETGM_DIFFICULTY_OFFLINE_TEST /target:exe "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_RESCUE_REWARDS compilation failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_RESCUE_REWARDS tests failed.' }
}
finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
}

# Check the Unity call sites separately; the offline build cannot execute them.
function Read-Source($file) {
    $source = Get-Content -LiteralPath (Resolve-EtgmSrc $file) -Raw
    return $source -replace '//[^\r\n]*|(?s:/\*.*?\*/)', ''
}
$boss = Read-Source 'EtgMultiplayerBossRevival.cs'
$life = Read-Source 'EtgMultiplayerLifecycle.cs'
$chest = Read-Source 'EtgMultiplayerChestRevival.cs'
$rewards = Read-Source 'EtgMultiplayerDifficultyRewards.cs'

# The offline API receives a single boolean; verify which game modes feed it.
$exempt = [regex]::Match($rewards, '\bbool\s+exempt\s*=[^;]+;').Value
if ($exempt -cnotmatch '\bInTutorial\b' -or $exempt -cnotmatch '\bGameMode\.SHORTCUT\b' -or
    $exempt -cnotmatch '\bGameMode\.BOSSRUSH\b' -or
    $rewards -cnotmatch 'DifficultyRewardsPolicy\.ComputeBossMetaCurrencyReward\([^,]+,[^,]+,\s*exempt\s*,') {
    throw 'Boss Rush, tutorial and shortcut must feed the boss reward exemption.'
}

if ($boss -cnotmatch 'life\.reason\s*==\s*LifeReasonMidRunWait\s*\)\s*continue;' -or
    $boss -cnotmatch 'isMidRunWait\s*=\s*\w+\.reason\s*==\s*LifeReasonMidRunWait\b' -or
    $boss -cnotmatch 'DifficultyRewardsPolicy\.TryGetBossReviveVitals\s*\([^;]*,\s*isMidRunWait\s*,') {
    throw 'Boss revival must exclude mid-run wait both at selection and when applying vitals.'
}
if ($life -cnotmatch 'DifficultyRewardsPolicy\.GetRescueDurationSeconds\s*\(\s*GetActiveFloorPlayerCount\(\)\s*,\s*GetActiveFloorDifficultyRules\(\)' -or
    $life -cnotmatch 'DifficultyRewardsPolicy\.GetRescueRecoveryVitals\s*\(\s*GetActiveFloorDifficultyRules\(\)' -or
    $life -cnotmatch 'target\.progress\s*>=\s*RescueDuration\b' -or
    $life -cnotmatch 'life\.progress\s*>\s*RescueDuration\b' -or
    $life -cnotmatch 'pair\.Value\.progress\s*/\s*RescueDuration\b') {
    throw 'Rescue completion, packet limit, progress bar and recovery must use the active floor policy.'
}
if ($chest -cnotmatch 'FindChestRevivalTarget\([^)]*\)\s*\{\s*return\s+-1;\s*\}' -or
    $chest -cnotmatch 'UpdateCoopChestMode\(\)\s*\{[^}]*SetCoopChestMode\(false\);' -or
    ($life + $chest) -cmatch 'SetCoopChestMode\(\s*true\s*\)') {
    throw 'Revival chest targeting and host chest mode must remain disabled.'
}
Write-Output 'DIFFICULTY_RESCUE_REWARDS static wiring passed'
