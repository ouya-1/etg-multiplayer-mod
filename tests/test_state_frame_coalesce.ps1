#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src')
)
$ErrorActionPreference = 'Stop'

$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$tempDir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-state-coalesce-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempDir
$exe = Join-Path $tempDir 'StateFrameCoalesceTests.exe'

try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if (-not (Test-Path -LiteralPath $compiler)) { throw "C# 5 compiler not found: $compiler" }

    $files = @(
        (Join-Path $source 'EtgMultiplayerProtocol.cs'),
        (Join-Path $source 'EtgMultiplayerReliableStream.cs'),
        (Join-Path $source 'EtgMultiplayerTransport.cs'),
        (Join-Path $source 'EtgMultiplayerTransportPolicy.cs'),
        (Join-Path $source 'EtgMultiplayerSteamSocketsNative.cs'),
        (Join-Path $source 'EtgMultiplayerSteamSocketsTransport.cs'),
        (Join-Path $source 'EtgMultiplayerStateCoalesce.cs'),
        (Join-Path $PSScriptRoot 'steam-sockets\FakeBridgeExports.cs'),
        (Join-Path $PSScriptRoot 'StateFrameCoalesceTests.cs')
    )

    $argsList = @('-nologo', '-noconfig', '-langversion:5', '-platform:x64', '-optimize+', '-codepage:65001',
        '-r:System.dll', '-r:System.Core.dll', "-out:$exe") + $files
    $compileOut = @(& $compiler @argsList 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $compileOut | Write-Output
        throw "StateFrameCoalesceTests compile failed (exit=$LASTEXITCODE)."
    }

    $runOut = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $exit = $LASTEXITCODE
    $runOut | Write-Output
    if ($exit -ne 0) {
        throw "StateFrameCoalesceTests failed (exit=$exit)."
    }
    Write-Output "STATE_FRAME_COALESCE_RESULT passed"
} finally {
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
