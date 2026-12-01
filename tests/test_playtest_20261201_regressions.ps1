param()

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw "C# 5 compiler not found: $compiler" }

$tempDir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-pt20261201-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempDir -Force
$exe = Join-Path $tempDir 'Playtest20261201RegressionTests.exe'
try {
    & $compiler /nologo /utf8output /codepage:65001 /langversion:5 /optimize+ /warn:0 "/out:$exe" `
        (Join-Path $project 'src\EtgMultiplayerProtocol.cs') `
        (Join-Path $project 'src\EtgMultiplayerReliableStream.cs') `
        (Join-Path $project 'src\EtgMultiplayerProjectileWire.cs') `
        (Join-Path $project 'src\EtgMultiplayerTransport.cs') `
        (Join-Path $project 'src\EtgMultiplayerTransportPolicy.cs') `
        (Join-Path $project 'src\EtgMultiplayerPastSceneWire.cs') `
        (Join-Path $project 'src\EtgMultiplayerHybridTransport.cs') `
        (Join-Path $PSScriptRoot 'Playtest20261201RegressionTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: exit=$LASTEXITCODE" }
    & $exe $project
    if ($LASTEXITCODE -ne 0) { throw "Playtest20261201RegressionTests failed: exit=$LASTEXITCODE" }
}
finally {
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
