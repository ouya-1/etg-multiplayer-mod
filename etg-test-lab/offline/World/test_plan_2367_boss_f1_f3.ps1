#requires -Version 7.0
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$project = Get-Item -LiteralPath (Join-Path $PSScriptRoot '../../..')
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyRules.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyBoss.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyBossF1To3.cs')
    (Join-Path $PSScriptRoot 'DifficultyBossF1To3Tests.cs')
)
# Use only the scratch root supplied by the runner; do not fall back elsewhere.
if ([string]::IsNullOrWhiteSpace($env:TEMP) -or [string]::IsNullOrWhiteSpace($env:TMP) -or
    -not [IO.Path]::IsPathFullyQualified($env:TEMP) -or -not [IO.Path]::IsPathFullyQualified($env:TMP)) {
    throw 'TEMP and TMP must both be set to an existing absolute scratch directory.'
}
$tempRoot = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($env:TEMP))
$tmpRoot = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($env:TMP))
if ($tempRoot -ne $tmpRoot -or $tempRoot.StartsWith('\\', [StringComparison]::Ordinal) -or
    ([IO.DriveInfo]::new([IO.Path]::GetPathRoot($tempRoot))).DriveType -ne [IO.DriveType]::Fixed) {
    throw 'TEMP and TMP must name the same local scratch directory.'
}
for ($dir = [IO.DirectoryInfo]::new($tempRoot); $dir; $dir = $dir.Parent) {
    if (!$dir.Exists -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $dir.FullName -eq $project.FullName) {
        throw 'TEMP must be an existing directory outside the repository with no reparse-point ancestors.'
    }
}
$out = Join-Path $tempRoot ('DifficultyBossF1To3-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
$exe = Join-Path $out 'DifficultyBossF1To3Tests.exe'
$priorTemp, $priorTmp = $env:TEMP, $env:TMP
try {
    $env:TEMP = $out
    $env:TMP = $out
    & $csc /nologo /codepage:65001 /langversion:5 /define:ETGM_DIFFICULTY_OFFLINE_TEST /target:exe "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_BOSS_F1_F3 compilation failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_BOSS_F1_F3 tests failed.' }
}
finally {
    $env:TEMP = $priorTemp
    $env:TMP = $priorTmp
    if ([IO.File]::Exists($exe)) { [IO.File]::Delete($exe) }
    [IO.Directory]::Delete($out)
}

# Verify catalog registration and Unity-only wiring separately from the offline policy tests.
$boss = (Get-Content -LiteralPath $sources[1] -Raw) -replace '//[^\r\n]*|(?s:/\*.*?\*/)', ''
$catalog = (Get-Content -LiteralPath $sources[2] -Raw) -replace '//[^\r\n]*|(?s:/\*.*?\*/)', ''
if ($boss -cnotmatch '\bstatic\s+DifficultyBossRegistry\s*\(\s*\)\s*\{[^}]*\bDifficultyBossCatalog\.RegisterFloor1To3Bosses\s*\(\s*\)\s*;' -or
    $catalog -cnotmatch '\binternal\s+static\s+partial\s+class\s+DifficultyBossCatalog\b' -or
    $catalog -cnotmatch '\bDifficultyBossRegistry\.RegisterEntry\s*\(') {
    throw 'The registry must initialize the floor 1-3 catalog.'
}
if ($boss -cnotmatch '\bDifficultyBossRegistry\.IsCombatContextEligible\s*\(' -or
    $boss -cnotmatch '\bDifficultyBossRegistry\.TryGetEntryForEncounter\s*\(' -or
    $boss -cnotmatch '\.TryGetLeafRule\s*\(') {
    throw 'Runtime boss selection must use the combat, encounter and leaf policies.'
}
if ($boss -cnotmatch '\bRegisterDifficultyBossPatches\s*\(' -or
    $boss -cnotmatch 'typeof\s*\(\s*BasicAttackBehavior\s*\)\s*,\s*"UpdateCooldowns"[^;]*\bpostfix\s*:' -or
    $boss -cnotmatch '\.rollStats\.GetModifiedTime\s*\(' -or
    $boss -cnotmatch '\bDifficultyBossRegistry\.ComputeSafeAttackCooldown\s*\(' -or
    $boss -cnotmatch '\bspeculator\.AttackCooldown\s*=(?!=)') {
    throw 'Missing BasicAttackBehavior.UpdateCooldowns hook or safe attack cooldown application.'
}
if (($boss + $catalog) -cmatch '\.\s*(CooldownScale|GlobalCooldown|GroupCooldown|Cooldown)\s*[-+*/]?=(?!=)') {
    throw 'Boss difficulty must not write native cooldown scales, groups or leaf templates.'
}
Write-Output 'DIFFICULTY_BOSS_F1_F3 static wiring passed'
