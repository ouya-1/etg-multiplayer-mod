# Run with pwsh -NoProfile. All outputs belong to a fresh temp directory.
param([switch]$WrongLocalId)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$product = Join-Path $root 'src/EtgMultiplayerCompatPickups.cs'
$out = Join-Path $env:TEMP ('etgm-compat-pickup-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
$exe = Join-Path $out 'catalog.exe'
if ($WrongLocalId) {
    $text = [IO.File]::ReadAllText($product)
    $needle = 'localId = found;'
    if ($text.Split([string[]]@($needle), [StringSplitOptions]::None).Length -ne 2) { throw 'Control not applicable' }
    $product = Join-Path $out 'WrongLocalId.cs'
    [IO.File]::WriteAllText($product, $text.Replace($needle, 'localId = 900;'))
}
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
& $csc /nologo /langversion:5 /target:exe "/out:$exe" $product (Join-Path $PSScriptRoot 'CompatPickupCatalogTests.cs')
if ($LASTEXITCODE) { throw "Compile failed: $LASTEXITCODE; output=$out" }
"output=$out"
& $exe
exit $LASTEXITCODE
