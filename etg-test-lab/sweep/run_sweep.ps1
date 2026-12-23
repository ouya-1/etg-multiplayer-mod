#requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Pilot')]
param(
    [Parameter(ParameterSetName='Pilot')][switch]$Pilot10,
    [Parameter(Mandatory,ParameterSetName='Selected')][string]$Ids,
    [Parameter(Mandatory,ParameterSetName='All')][switch]$AllGuns,
    [ValidateRange(1,500)][int]$ShardSize = 10,
    [ValidateRange(1,3600)][int]$TimeoutPerShardSec = 360,
    [ValidateSet('Both','Host','Client')][string]$Directions = 'Both',
    [switch]$Gunslinger,
    [switch]$ShotTrace,
    [ValidateSet('headless','desktop')][string]$Mode = 'headless',
    [string]$CandidateDll = '',
    [int]$Seed = 892748981,
    [string]$OutDir = ''
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw '需要 Windows 上的 PowerShell 7。' }
$lab = Split-Path -Parent $PSScriptRoot
$mod = Split-Path -Parent $lab
$runs = Join-Path $lab 'runs'
$runner = Join-Path $lab 'run_e2e_duo.ps1'
$catalog = Join-Path $lab 'catalog\catalog.json'
$analyzer = Join-Path $PSScriptRoot 'analyze_sweep.py'
$sets = @((Get-Command $runner).Parameters['Scenario'].Attributes |
    Where-Object { $_ -is [Management.Automation.ValidateSetAttribute] })
if ($sets.Count -eq 0 -or $sets[0].ValidValues -notcontains 'gun_sweep') {
    throw '请先集成 gun_sweep 到 launcher 和 Driver。'
}
if (-not $CandidateDll) { $CandidateDll = Join-Path $mod 'build\EtgMultiplayerMod.dll' }
$CandidateDll = (Resolve-Path -LiteralPath $CandidateDll).Path
if (-not $CandidateDll.StartsWith($mod + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'CandidateDll 必须位于 mod 仓库内。'
}
if ($AllGuns) {
    $doc = Get-Content -LiteralPath $catalog -Raw | ConvertFrom-Json
    if ($doc.guns -isnot [array] -or $doc.guns.Count -eq 0) { throw '缺少非空 guns 数组。' }
    $selected = @(foreach ($g in $doc.guns) { [string]$g.pickupObjectId })
} elseif ($PSCmdlet.ParameterSetName -eq 'Selected') {
    $selected = @($Ids.Split(',') | ForEach-Object { $_.Trim() })
} else { $selected = @('0','1','2','8','10','20','21','54','149','177') }
$seen = [Collections.Generic.HashSet[int]]::new()
$numbers = @(foreach ($v in $selected) {
    if ($v -notmatch '^(0|[1-9][0-9]*)$') { throw "非法 ID: $v" }
    $n = [int]$v
    if (-not $seen.Add($n)) { throw "重复 ID: $n" }
    $n
})
if ($numbers.Count -eq 0) { throw 'ID 列表为空。' }
if ($AllGuns) { $numbers = @($numbers | Sort-Object) }
if (-not $OutDir) {
    $OutDir = Join-Path $runs ((Get-Date -Format 'yyyyMMdd_HHmmss_fff') + '_gun_sweep')
}
$OutDir = [IO.Path]::GetFullPath($OutDir,$PWD.ProviderPath).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($OutDir) -ine $runs -or
    [IO.Path]::GetFileName($OutDir) -notmatch '^[A-Za-z0-9_-]+_gun_sweep$') {
    throw 'OutDir 必须是 lab/runs 下以 _gun_sweep 结尾的直接子目录。'
}
$driveArgs = @('--sweep-dir',$OutDir,'--drive','--candidate',$CandidateDll,
               '--ids',($numbers -join ','),'--seed',$Seed,'--size',$ShardSize,
               '--timeout',$TimeoutPerShardSec,'--directions',$Directions.ToLowerInvariant())
$driveArgs += @('--mode',$Mode)
if ($Gunslinger) { $driveArgs += '--gunslinger' }
if ($ShotTrace) { $driveArgs += '--shot-trace' }
& python -I -S -B $analyzer @driveArgs
exit $LASTEXITCODE
