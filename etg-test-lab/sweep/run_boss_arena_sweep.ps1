#requires -Version 7.0
<#
.SYNOPSIS
Run one arena mode via the lab's isolated duo runner. LargeArena and
Catacombs use a fresh duo per GUID. Native chains include prerequisites.
For multiple runs, OutDir holds the combined report; the root launcher
owns each fresh sibling directory under runs, never a shared output.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('large_arena','catacombs','forge','bullethell','past_pilot')]
    [string]$Mode,
    [string[]]$Guids,
    [ValidateRange(1,3600)][int]$TimeoutSec = 240,
    [string]$OutDir = '',
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
$Mode = $Mode.ToLowerInvariant()
$lab = Split-Path -Parent $PSScriptRoot
$runs = Join-Path $lab 'runs'
$e2eScript = Join-Path $lab 'run_e2e_duo.ps1'
$driver = Join-Path $lab 'runner\DriverPlugin.cs'
$analyzer = Join-Path $PSScriptRoot 'analyze_boss_arena_sweep.py'
$catalog = Get-Content -Raw -LiteralPath (Join-Path $lab 'catalog\catalog.json') | ConvertFrom-Json
$names = @{
    large_arena = @('Helicopter','MetalGearRat')
    catacombs = @('DemonWall','BossStatuesDummy')
    forge = @('DraGun','AdvancedDraGun')
    bullethell = @('Lich','Megalich','Infinilich')
    past_pilot = @('BossFinalRogue')
}
$allowed = @(foreach ($name in $names[$Mode]) {
    $boss = @($catalog.bosses | Where-Object name -ceq $name)
    if ($boss.Count -ne 1 -or $boss[0].myGuid -cnotmatch '\A[0-9a-f]{32}\z') { throw "Missing or ambiguous catalog boss: $name" }
    $boss[0].myGuid
})
$selected = $allowed
if ($PSBoundParameters.ContainsKey('Guids')) {
    $ids = @(($Guids -join ',').Split(',') | ForEach-Object { $_.Trim().ToLowerInvariant() })
    $selected = @($allowed | Where-Object { $_ -cin $ids })
    if (!$selected.Count -or $selected.Count -ne $ids.Count) {
        throw "Use distinct GUIDs for $Mode from: $($allowed -join ',')"
    }
}
$independent = $Mode -in 'large_arena','catacombs'
# A later native phase requires the preceding bodies, never spawn its prefab.
if (!$independent) { $selected = $allowed[0..([array]::IndexOf($allowed, $selected[-1]))] }
$jobs = if ($independent) { $selected } else { $selected -join ',' }
$jobs = @($jobs)

# Do not patch the root runner, bypass its safeguards or fall back to enemy_sweep.
$scenario = (Get-Command -Name $e2eScript).Parameters['Scenario']
$src = Get-Content -Raw -LiteralPath $driver
if ('boss_arena_sweep' -cnotin $scenario.Attributes.ValidValues -or
    $src -cnotmatch '"boss_arena_sweep"' -or $src -cnotmatch 'Env\("BOSS_ARENA_MODE"\)' -or
    $src -cnotmatch 'Env\("BOSS_ARENA_GUID"\)' -or $src -cnotmatch '"boss_arena_floor_sync"' -or
    $src -cnotmatch '"boss_arena_case"' -or $src -cnotmatch '"boss_arena_end"') {
    Write-Warning 'boss_arena_sweep is not integrated in the root launcher and Driver. No game started.'
    exit 2
}
$null = Get-Command python -CommandType Application
$pwshExe = Get-Command pwsh -CommandType Application -ErrorAction Stop | Select-Object -First 1
if (!(Test-Path -LiteralPath $analyzer -PathType Leaf)) { throw 'Arena analyzer is missing.' }
if (!$OutDir) { $OutDir = Join-Path $runs ((Get-Date -Format yyyyMMdd_HHmmss_fff) + '_boss_arena_' + $Mode) }
$OutDir = [IO.Path]::GetFullPath($OutDir, $PWD.ProviderPath).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($OutDir) -ine $runs -or
    [IO.Path]::GetFileName($OutDir) -cnotmatch '\A[a-zA-Z0-9_-][a-zA-Z0-9_.-]*[a-zA-Z0-9_-]\z' -or
    (Test-Path -LiteralPath $OutDir)) { throw 'OutDir must be a fresh direct child of etg-test-lab\runs.' }
for ($dir = [IO.DirectoryInfo]$runs; $null -ne $dir; $dir = $dir.Parent) {
    if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'No reparse points in runs path.' }
}
$parts = @()
if ($jobs.Count -gt 1) {
    $parts = @(foreach ($id in $jobs) { $OutDir + '_' + $id.Substring(0,8) })
    if ($parts | Where-Object { Test-Path -LiteralPath $_ }) { throw 'A run output already exists.' }
}

if ($ValidateOnly) {
    $plan = @(for ($i = 0; $i -lt $jobs.Count; $i++) {
        [ordered]@{ guid = $jobs[$i]; outDir = $(if ($parts.Count) { $parts[$i] } else { $OutDir }) }
    })
    [ordered]@{ scenario = 'boss_arena_sweep'; mode = $Mode; renderMode = 'headless'
        timeoutSec = $TimeoutSec; owner = $OutDir; hostIsolation = 'pwsh-per-duo'; jobs = $plan } |
        ConvertTo-Json -Depth 4 -Compress
    exit 0
}
if ($parts.Count) { $null = New-Item -Path $OutDir -ItemType Directory }

# Respect the child's actual exit code even if the caller enables native errors.
$PSNativeCommandUseErrorActionPreference = $false
$oldMode = $env:ETG_LAB_BOSS_ARENA_MODE
$oldGuid = $env:ETG_LAB_BOSS_ARENA_GUID
$launchExit = 0
try {
    for ($i = 0; $i -lt $jobs.Count; $i++) {
        $dest = if ($parts.Count) { $parts[$i] } else { $OutDir }
        $env:ETG_LAB_BOSS_ARENA_MODE = $Mode
        $env:ETG_LAB_BOSS_ARENA_GUID = $jobs[$i]
        # The root runner Add-Type loads ProbeBackgroundDesktop into its process.
        # A new process per duo prevents the second pair from seeing duplicate types.
        & $pwshExe.Source -NoProfile -ExecutionPolicy Bypass -File $e2eScript -Scenario boss_arena_sweep -Mode headless -TimeoutSec $TimeoutSec -OutDir $dest -SkipCompare
        $launchExit = $LASTEXITCODE
        if ($launchExit -ne 0) { break } # Do not launch another pair after a failed cleanup.
    }
} finally {
    $env:ETG_LAB_BOSS_ARENA_MODE = $oldMode
    $env:ETG_LAB_BOSS_ARENA_GUID = $oldGuid
}
$analysis = @('--run-dir',$OutDir,'--mode',$Mode,'--guids',($selected -join ','),'--launcher-exit',"$launchExit")
foreach ($part in $parts) { $analysis += @('--part',$part) }
# A YELLOW verdict is exit 2 even under callers that promote native errors.
& python -B $analyzer @analysis
exit $LASTEXITCODE
