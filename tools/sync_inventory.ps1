param(
    [Parameter(Mandatory)][string]$Run,
    [Parameter(Mandatory)][int]$MatrixVersion,
    [string]$Audit = 'local/sync-audit-20261009-000500'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path -Parent $PSScriptRoot
$runPath = [IO.Path]::GetFullPath((Join-Path $project $Run))
if ((Split-Path -Parent $runPath) -ne (Join-Path $project 'local') -or
    -not (Test-Path -LiteralPath (Join-Path $runPath 'before.json'))) { throw 'Existing implementation run required.' }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$work = Join-Path $runPath "catalog-$stamp"
New-Item -ItemType Directory -Path $work | Out-Null
$commands = [Collections.Generic.List[object]]::new()
function Execute([string]$Tool, [string[]]$Arguments, [string]$Label) {
    $log = Join-Path $work "$Label.log"
    $text = & $Tool @Arguments 2>&1
    $code = $LASTEXITCODE
    [IO.File]::WriteAllLines($log, @($text | ForEach-Object { [string]$_ }), [Text.UTF8Encoding]::new($false))
    $commands.Add(@{ tool = $Tool; arguments = $Arguments; exit = $code; log = $log
        sha256 = (Get-FileHash -LiteralPath $log).Hash })
    $commands | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $work 'commands.json') -Encoding utf8
    Write-Output "$Label exit=$code"
    if ($code -ne 0) { throw "$Label failed; evidence: $log" }
}
$output = Join-Path $work 'bin'
$intermediate = (Join-Path $work 'obj') + '\'
Execute 'dotnet' @('build', (Join-Path $PSScriptRoot 'sync_inventory/Catalog.csproj'), '--nologo',
    '-v:q', "-p:BaseIntermediateOutputPath=$intermediate", '-o', $output) 'build'
$catalog = Join-Path $work 'current-catalog.jsonl'
Execute 'dotnet' @((Join-Path $output 'Catalog.dll'), $project, $catalog) 'catalog'
$inventory = Join-Path $runPath "full-inventory-$stamp"
Execute 'py' @('-3.13', (Join-Path $PSScriptRoot 'sync_inventory.py'), '--project', $project,
    '--run', $runPath, '--audit', [IO.Path]::GetFullPath((Join-Path $project $Audit)),
    '--catalog', $catalog, '--out', $inventory, '--matrix-version', [string]$MatrixVersion) 'inventory'
Write-Output "INVENTORY $inventory"
