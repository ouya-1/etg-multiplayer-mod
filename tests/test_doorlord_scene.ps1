#requires -Version 7.0
param(
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = if ($OutputDirectory) {
    [IO.Path]::GetFullPath($OutputDirectory, $project)
} else {
    Join-Path $project 'build\issue617\doorlord-scene'
}
if (Test-Path -LiteralPath $output) { throw "OutputDirectory must be fresh: $output" }
$null = New-Item -ItemType Directory -Path $output
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

$wireDirectory = Join-Path $output 'wire'
$null = New-Item -ItemType Directory -Path $wireDirectory
$wireSource = Join-Path $project 'src\EtgMultiplayerDoorLordSceneWire.cs'
$slice = Join-Path $project 'src\EtgMultiplayerPacketSlice.cs'
$wireFixture = Join-Path $project 'tests\DoorLordSceneWireTests.cs'
$wireProtocol = Join-Path $wireDirectory 'WireProtocolStub.cs'
[IO.File]::WriteAllText($wireProtocol, @'
namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const byte Revision = 210;
    }
}
'@, [Text.UTF8Encoding]::new($false))
$wireExe = Join-Path $wireDirectory 'DoorLordSceneWireTests.exe'
& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$wireExe" `
    $wireSource $wireFixture $wireProtocol $slice 2>&1 |
    Tee-Object -FilePath (Join-Path $wireDirectory 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Door Lord wire compilation failed: $wireDirectory" }
& $wireExe | Tee-Object -FilePath (Join-Path $wireDirectory 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Door Lord wire checks failed: $wireDirectory" }

$productDirectory = Join-Path $output 'product'
$null = New-Item -ItemType Directory -Path $productDirectory
$productSources = @(
    (Join-Path $project 'src\EtgMultiplayerDoorLordScene.cs'),
    (Join-Path $project 'src\EtgMultiplayerDoorLordSceneWire.cs'),
    (Join-Path $project 'tests\DoorLordSceneProductTests.cs'),
    $slice,
    $wireProtocol
)
$productExe = Join-Path $productDirectory 'DoorLordSceneProductTests.exe'
& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$productExe" `
    @productSources 2>&1 | Tee-Object -FilePath (Join-Path $productDirectory 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Door Lord product compilation failed: $productDirectory" }
& $productExe | Tee-Object -FilePath (Join-Path $productDirectory 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Door Lord product checks failed: $productDirectory" }

[ordered]@{
    issue = 617
    protocol = 210
    wire = 'passed'
    productClr = 'passed'
    nativeUnityExecution = $false
    productAcceptance = $false
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
Write-Output "DOORLORD-SCENE PASS $output"
