param(
    [string]$OutputDirectory,
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = (Resolve-Path -LiteralPath $SourceRoot).Path
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path (Split-Path -Parent $PSScriptRoot) ('build\minigame-authority-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $run) { throw "OutputDirectory must be a fresh path: $run" }
[void](New-Item -ItemType Directory -Path $run)
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$sources = @(
    'src\EtgMultiplayerProtocol.cs',
    'src\EtgMultiplayerReliableStream.cs',
    'src\EtgMultiplayerBossChildrenWire.cs',
    'src\EtgMultiplayerPacketSlice.cs',
    'src\EtgMultiplayerMinigameAuthorityWire.cs',
    'src\EtgMultiplayerMinigameAuthorityState.cs',
    'src\EtgMultiplayerParallelPunchoutState.cs'
) | ForEach-Object { Join-Path $project $_ }
$fixture = Join-Path $PSScriptRoot 'MinigameAuthorityWireTests.cs'
$exe = Join-Path $run 'MinigameAuthorityWireTests.exe'
& $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" `
    "-r:$framework\System.dll" "-r:$framework\System.Core.dll" $sources $fixture
if ($LASTEXITCODE -ne 0) { throw "Minigame authority compilation failed: $run" }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Minigame authority regression failed: $run" }
$runtimeSources = $sources + (@(
    'src\EtgMultiplayerCompatPickups.cs',
    'src\EtgMultiplayerCompatCatalogHello.cs',
    'src\EtgMultiplayerCompatWireMap.cs',
    'src\EtgMultiplayerMinigameAuthority.cs'
) | ForEach-Object { Join-Path $project $_ })
# Bind the actual per-plugin field; the CLR fixture supplies native objects, not a lookup implementation.
$field = @(Select-String -LiteralPath (Join-Path $project 'src\EtgMultiplayerIdentity.cs') -Pattern '^\s*private CompatPickupWireMap pickupWireMap;\s*$')
if ($field.Count -ne 1) { throw 'Product pickupWireMap field not found.' }
$boundary = Join-Path $run 'PunchoutMapField.cs'
[IO.File]::WriteAllText($boundary, "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $($field[0].Line) } }")
$runtimeSources += $boundary, (Join-Path $PSScriptRoot 'CompatConsumableTypes.cs')
$runtimeFixture = Join-Path $PSScriptRoot 'MinigameAuthorityRuntimeTests.cs'
$runtimeExe = Join-Path $run 'MinigameAuthorityRuntimeTests.exe'
& $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$runtimeExe" `
    "-r:$framework\System.dll" "-r:$framework\System.Core.dll" $runtimeSources $runtimeFixture
if ($LASTEXITCODE -ne 0) { throw "Minigame runtime compilation failed: $run" }
& $runtimeExe 2>&1 | Tee-Object -FilePath (Join-Path $run 'runtime.log')
if ($LASTEXITCODE -ne 0) { throw "Minigame runtime regression failed: $run" }
Write-Output "MINIGAME-AUTHORITY-EVIDENCE $run"
exit 0
