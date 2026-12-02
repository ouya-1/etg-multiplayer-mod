param(
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'build\baby-dragun-613')
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$output = [IO.Path]::GetFullPath($OutputDirectory)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $root 'build'))
if (-not $output.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar,
        [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OutputDirectory must be inside this worktree build directory.'
}
if (Test-Path -LiteralPath $output) { throw 'OutputDirectory must be fresh: ' + $output }
New-Item -ItemType Directory -Force -Path $output | Out-Null

$wire = Join-Path $root 'src\EtgMultiplayerBabyDragunWire.cs'
$protocol = Join-Path $root 'src\EtgMultiplayerProtocol.cs'
$reliable = Join-Path $root 'src\EtgMultiplayerReliableStream.cs'
$companions = Join-Path $root 'src\EtgMultiplayerCompanionsWire.cs'
$slice = Join-Path $root 'src\EtgMultiplayerPacketSlice.cs'
$wireTests = Join-Path $root 'tests\BabyDragunWireTests.cs'
$wireExe = Join-Path $output 'BabyDragunWireTests.exe'
& $csc -nologo -langversion:5 -target:exe "-main:BabyDragunWireTests" "-out:$wireExe" $wire $protocol $reliable $companions $slice $wireTests
if ($LASTEXITCODE -ne 0) { throw 'BabyDragun wire test compile failed.' }
& $wireExe
if ($LASTEXITCODE -ne 0) { throw 'BabyDragun wire test failed.' }

$captureTests = Join-Path $root 'tests\BabyDragunCaptureTests.cs'
$captureStubs = Join-Path $root 'tests\BabyDragunCaptureStubs.cs'
$runtime = Join-Path $root 'src\EtgMultiplayerBabyDragun.cs'
$cache = Join-Path $root 'src\EtgMultiplayerSceneAssetCache.cs'
$captureExe = Join-Path $output 'BabyDragunCaptureTests.exe'
$mapSources = @('EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatCatalogHello.cs') | ForEach-Object { Join-Path $root "src\$_" }
$types = Join-Path $PSScriptRoot 'CompatConsumableTypes.cs'
if (Test-Path -LiteralPath $types) { $mapSources += $types }
& $csc -nologo -langversion:5 -target:exe "-main:BabyDragunCaptureTests" "-out:$captureExe" $wire $protocol $reliable $companions $slice $runtime $cache $captureStubs $captureTests @mapSources
if ($LASTEXITCODE -ne 0) { throw 'BabyDragun capture test compile failed.' }
& $captureExe
if ($LASTEXITCODE -ne 0) { throw 'BabyDragun capture test failed.' }

Write-Host ('BABY-DRAGUN-613 PASS output=' + $output)
