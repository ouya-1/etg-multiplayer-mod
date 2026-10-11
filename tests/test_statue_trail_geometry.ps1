param([string]$OutputDirectory = '')

# Offline gate for the statue combat-trail geometry core (r87): compile the shipped
# Unity-free src/EtgMultiplayerStatueTrailGeometry.cs together with the wire constants it
# references and its cases, then run the geometry decision table off-line.  Nothing here
# touches the product binary, the deployed plugin or a save.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Use Windows PowerShell 5.1 for .NET Framework validation.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\probe-statue-trail-geometry-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/' }
if (Test-Path -LiteralPath $out) { throw "Attempt exists, preserved: $out" }
$null = New-Item -ItemType Directory -Path $out

$sources = @(
    (Join-Path $project 'src\EtgMultiplayerStatueTrailWire.cs'),
    (Join-Path $project 'src\EtgMultiplayerStatueTrailGeometry.cs'),
    (Join-Path $project 'src\EtgMultiplayerProtocol.cs'),
    (Join-Path $project 'src\EtgMultiplayerReliableStream.cs'),
    (Join-Path $PSScriptRoot 'StatueTrailGeometryCases.cs')
)
$inputs = @($sources) + @($PSCommandPath)
$hashRows = $inputs | ForEach-Object {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $bytes = [System.IO.File]::ReadAllBytes($_)
    $digest = ([System.BitConverter]::ToString($sha.ComputeHash($bytes))).Replace('-', '')
    [pscustomobject]@{ Path = $_; Algorithm = 'SHA256'; Hash = $digest }
}
$hashRows | Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8
foreach ($source in $sources) { Copy-Item -LiteralPath $source -Destination $out }

$dll = Join-Path $out 'StatueTrailGeometry.dll'
$frozenSources = @($sources | ForEach-Object { Join-Path $out (Split-Path -Leaf $_) })
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw "csc.exe not found: $compiler" }
$compileLog = & $compiler -nologo -langversion:5 -codepage:65001 -target:library "-out:$dll" @frozenSources 2>&1
$compileLog | Out-File -LiteralPath (Join-Path $out 'compile.log') -Encoding UTF8
if ($LASTEXITCODE -ne 0) { throw "statue-trail geometry compile failed: $out`n$compileLog" }
Add-Type -Path $dll

$failures = [int][StatueTrailGeometryCases]::Run($out)
"STATUE-TRAIL-GEOMETRY failures=$failures $out"
if ($failures -gt 0) { exit 1 }
