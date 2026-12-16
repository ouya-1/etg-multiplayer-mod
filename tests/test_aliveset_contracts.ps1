param([string]$OutputDirectory = '')

# Offline gate for the enemy alive-set convergence (plan V-6 / user ruling #7):
# compile the shipped Unity-free decision core together with its cases and run the
# decision table off-line, the same way test_r4_contracts.ps1 compiles the goop
# contract.  Nothing here touches the product binary, the deployed plugin or a save.
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Use Windows PowerShell 5.1 for .NET Framework validation.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\probe-aliveset-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/' }
if (Test-Path -LiteralPath $out) { throw "Attempt exists, preserved: $out" }
$null = New-Item -ItemType Directory -Path $out

$sources = @(
    (Resolve-EtgmSrc $project 'EtgMultiplayerEnemyScope.cs'),
    (Join-Path $PSScriptRoot 'AliveSetContractCases.cs')
)
$inputs = @($sources) + @($PSCommandPath)
$inputs | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8
foreach ($source in $sources) { Copy-Item -LiteralPath $source -Destination $out }

$dll = Join-Path $out 'AliveSetContracts.dll'
$frozenSources = @($sources | ForEach-Object { Join-Path $out (Split-Path -Leaf $_) })
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw "csc.exe not found: $compiler" }
$compileLog = & $compiler -nologo -langversion:5 -codepage:65001 -target:library "-out:$dll" @frozenSources 2>&1
$compileLog | Out-File -LiteralPath (Join-Path $out 'compile.log') -Encoding UTF8
if ($LASTEXITCODE -ne 0) { throw "alive-set contract compile failed: $out`n$compileLog" }
Add-Type -Path $dll

$failures = [int][AliveSetContractCases]::Run($out)
"ALIVESET failures=$failures $out"
if ($failures -gt 0) { exit 1 }
