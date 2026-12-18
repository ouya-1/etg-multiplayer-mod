param()
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$repo = (Join-Path $PSScriptRoot '../../..')
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }

$tempDir = Join-Path $env:TEMP ('r2-batch1-tests-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
try {
    $stubCs = Join-Path $tempDir 'TimedOutFloorGateExtract.cs'
    $floorsText = Get-Content -LiteralPath (Resolve-EtgmSrc $repo 'EtgMultiplayerFloors.cs') -Raw -Encoding UTF8
    $m = [regex]::Match($floorsText, '(?s)internal struct TimedOutFloorGate\s*\{.*?\n        \}')
    if (-not $m.Success) { throw 'TimedOutFloorGate struct not found in EtgMultiplayerFloors.cs' }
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
        (Resolve-EtgmSrc $repo 'EtgMultiplayerProtocol.cs'),
        (Resolve-EtgmSrc $repo 'EtgMultiplayerReliableStream.cs'),
        (Resolve-EtgmSrc $repo 'EtgMultiplayerTransport.cs'),
        (Resolve-EtgmSrc $repo 'EtgMultiplayerTransportPolicy.cs'),
        (Resolve-EtgmSrc $repo 'EtgMultiplayerWorkScheduler.cs'),
        (Resolve-EtgmSrc $repo 'EtgMultiplayerGoopWire.cs'),
        (Resolve-EtgmSrc $repo 'EtgMultiplayerBaselineTransfer.cs'),
        $stubCs,
        (Join-Path $repo 'etg-test-lab/offline/Session/Batch1GoopRecoveryTests.cs')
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
