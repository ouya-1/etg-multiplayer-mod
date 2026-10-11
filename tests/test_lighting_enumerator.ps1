$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/lighting-enumerator-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
foreach ($path in @('src/EtgMultiplayerLightingEnumerator.cs', 'tests/LightingEnumeratorTests.cs',
    'tests/test_lighting_enumerator.ps1', 'src/EtgMultiplayerRoomLighting.cs', 'src/EtgMultiplayerRooms.cs')) {
    Copy-Item -LiteralPath (Join-Path $root $path) -Destination $out
}
$inputs = @(Get-ChildItem -LiteralPath $out -File)
$inputs | Get-FileHash |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation
$exe = Join-Path $out 'test.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 "-out:$exe" `
    (Join-Path $out 'EtgMultiplayerLightingEnumerator.cs') (Join-Path $out 'LightingEnumeratorTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Lighting enumerator compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'Lighting enumerator regression failed' }
Write-Output "LIGHTING-ENUMERATOR PASS $out (offline only; native hook not executed)"
