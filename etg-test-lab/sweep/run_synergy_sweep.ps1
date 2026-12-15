#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Specs = '',
    [string]$OutDir = '',
    [ValidateRange(1,3600)][int]$TimeoutSec = 180
)
$ErrorActionPreference = 'Stop'
$lab = Split-Path -Parent $PSScriptRoot
$runs = Join-Path $lab 'runs'
$launcher = Join-Path $lab 'run_e2e_duo.ps1'
$catalog = Join-Path $lab 'catalog\catalog.json'
$analyzer = Join-Path $PSScriptRoot 'analyze_synergy_sweep.py'
if (!$Specs) {
    $Specs = '65:365:111,39:327:209,204:347:407,200:360:406,14:181:182,202:20:475,76:10:402,40:22:35,43:143:379,134:41:295,228:14:176,8:153:298'
}
$seen = [Collections.Generic.HashSet[int]]::new()
$specsArray = @(foreach ($s in $Specs.Split(',')) {
    $s = $s.Trim()
    if ($s -notmatch '^(0|[1-9][0-9]*):(0|[1-9][0-9]*):(0|[1-9][0-9]*)$') {
        throw "Invalid spec: $s"
    }
    $a = [int[]]$s.Split(':')
    if (!$seen.Add($a[0]) -or $a[1] -eq $a[2]) { throw "Invalid/duplicate: $s" }
    $s
})
$Specs = $specsArray -join ','
if (!$OutDir) {
    $OutDir = Join-Path $runs ((Get-Date -Format yyyyMMdd_HHmmss_fff) + '_synergy_sweep')
}
$OutDir = [IO.Path]::GetFullPath($OutDir, $PWD.ProviderPath).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($OutDir) -ine $runs -or
    [IO.Path]::GetFileName($OutDir) -notmatch '^[A-Za-z0-9_-]+$' -or
    (Test-Path -LiteralPath $OutDir)) { throw 'Use a fresh direct child of lab\runs.' }
$sets = @((Get-Command $launcher).Parameters['Scenario'].Attributes |
    Where-Object { $_ -is [Management.Automation.ValidateSetAttribute] })
if (!$sets.Count -or $sets[0].ValidValues -notcontains 'synergy_sweep') {
    throw 'Integrate synergy_sweep into run_e2e_duo.ps1 first.'
}
foreach ($f in @($catalog, $analyzer)) {
    if (!(Test-Path -LiteralPath $f -PathType Leaf)) { throw "Missing $f" }
}
$python = (Get-Command python -CommandType Application).Source
$old = $env:ETG_LAB_SYNERGY_SPECS
try {
    $env:ETG_LAB_SYNERGY_SPECS = $Specs
    & pwsh -NoProfile -File $launcher -Scenario synergy_sweep -Mode headless -OutDir $OutDir -SkipCompare -TimeoutSec $TimeoutSec
    $launchCode = $LASTEXITCODE
} finally {
    $env:ETG_LAB_SYNERGY_SPECS = $old
}
$meta = Join-Path $OutDir 'run.json'
if (!(Test-Path -LiteralPath $meta -PathType Leaf)) {
    Write-Output '{"status":"YELLOW","error":"missing run.json"}'
    Write-Output 'RESIDUAL_ETG=UNKNOWN'
    exit 2
}
$m = Get-Content -Raw -LiteralPath $meta | ConvertFrom-Json
$manifest = @{ specs = $Specs; launcherExit = $launchCode } | ConvertTo-Json
$path = Join-Path $OutDir 'synergy_specs.json'
$stream = [IO.File]::Open($path, 'CreateNew', 'Write', 'None')
try {
    $bytes = [Text.Encoding]::UTF8.GetBytes($manifest)
    $stream.Write($bytes, 0, $bytes.Length)
} finally { $stream.Dispose() }
& $python -I -S -B $analyzer --run-dir $OutDir --catalog $catalog
$code = $LASTEXITCODE
Write-Output ("OUT_DIR=" + $OutDir)
Write-Output ("RESIDUAL_ETG=" + ($m.residualEtgCount ?? 'UNKNOWN'))
exit $code
