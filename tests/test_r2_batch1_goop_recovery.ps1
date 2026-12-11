param()
$ErrorActionPreference = 'Stop'

$repo = Split-Path -Parent $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }

$tempDir = Join-Path $env:TEMP ('r2-batch1-tests-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
try {
    $stubCs = Join-Path $tempDir 'TimedOutFloorGateExtract.cs'
    $floorsText = Get-Content -LiteralPath (Join-Path $repo 'src\EtgMultiplayerFloors.cs') -Raw -Encoding UTF8
    $m = [regex]::Match($floorsText, '(?s)internal struct TimedOutFloorGate\s*\{.*?\n        \}')
    if (-not $m.Success) { throw 'TimedOutFloorGate struct not found in src/EtgMultiplayerFloors.cs' }
    $stubCode = @"
using System;
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        $($m.Value)
    }
}
"@
    [System.IO.File]::WriteAllText($stubCs, $stubCode, [System.Text.Encoding]::UTF8)

    $exe = Join-Path $tempDir 'Batch1GoopRecoveryTests.exe'
    $sources = @(
        (Join-Path $repo 'src\EtgMultiplayerProtocol.cs'),
        (Join-Path $repo 'src\EtgMultiplayerReliableStream.cs'),
        (Join-Path $repo 'src\EtgMultiplayerTransport.cs'),
        (Join-Path $repo 'src\EtgMultiplayerTransportPolicy.cs'),
        (Join-Path $repo 'src\EtgMultiplayerWorkScheduler.cs'),
        (Join-Path $repo 'src\EtgMultiplayerGoopWire.cs'),
        (Join-Path $repo 'src\EtgMultiplayerBaselineTransfer.cs'),
        $stubCs,
        (Join-Path $repo 'tests\Batch1GoopRecoveryTests.cs')
    )
    $args = @('/nologo', '/langversion:5', '/target:exe', ('/out:' + $exe)) + $sources
    & $csc @args
    if ($LASTEXITCODE -ne 0) { throw "csc failed with exit $LASTEXITCODE" }

    & $exe
    $code = $LASTEXITCODE
    if ($code -ne 0) { throw "Batch1GoopRecoveryTests failed with exit $code" }
}
finally {
    if (Test-Path $tempDir) { Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue }
}
