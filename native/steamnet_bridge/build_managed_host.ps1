param(
    [string]$BridgePath = '',
    [string]$RuntimePath = '',
    [switch]$Test
)
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (-not $BridgePath) { $BridgePath = Join-Path $PSScriptRoot 'build\x64\Release\etgm_steamnet_bridge.dll' }
if (-not $RuntimePath) { $RuntimePath = Join-Path $PSScriptRoot 'testhost480\steam_api64.dll' }
$stamp = "$BridgePath.build.txt"
foreach ($path in @($BridgePath, $stamp, $RuntimePath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing input: $path" }
}
$expectedRuntime = 'e6d9bafb9a41e42fba7b21553db49f8719027af3f0deb23ff86cfc44d60e776d'
if ((Get-FileHash -LiteralPath $RuntimePath -Algorithm SHA256).Hash -ne $expectedRuntime) {
    throw 'Runtime is not the pinned SDK 1.65 DLL. Use prepare_testhost480.py first.'
}
$run = Join-Path $project ('build\next-round\steam-pair-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$package = Join-Path $run 'package'
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $package, $inputs
$sources = @(
    'src\Networking\EtgMultiplayerTransport.cs',
    'src\Networking\EtgMultiplayerProtocol.cs',
    'src\Networking\EtgMultiplayerReliableStream.cs',
    'src\Networking\EtgMultiplayerTransportPolicy.cs',
    'src\Runtime\EtgMultiplayerWorkScheduler.cs',
    'src\Gameplay\ItemsAndOther\Runtime\EtgMultiplayerBaselineTransfer.cs',
    'src\Networking\EtgMultiplayerSteamSocketsNative.cs',
    'src\Networking\EtgMultiplayerSteamSocketsTransport.cs',
    'native\steamnet_bridge\managed\SteamPairSession.cs',
    'native\steamnet_bridge\managed\SteamPairHost.cs'
)
$manifest = New-Object System.Collections.Generic.List[object]
function Snapshot([string]$source, [string]$destination) {
    $before = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
    Copy-Item -LiteralPath $source -Destination $destination
    $copy = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash
    if ($before -ne $copy -or $before -ne (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash) {
        throw "Input changed during snapshot: $source"
    }
    $manifest.Add([pscustomobject]@{ source = $source; snapshot = $destination; sha256 = $copy })
}
$compiled = @()
foreach ($source in $sources) {
    $original = Join-Path $project $source
    $destination = Join-Path $inputs ([IO.Path]::GetFileName($source))
    Snapshot $original $destination
    $compiled += $destination
}
Snapshot $BridgePath (Join-Path $package 'etgm_steamnet_bridge.dll')
Snapshot $stamp (Join-Path $package 'etgm_steamnet_bridge.dll.build.txt')
Snapshot $RuntimePath (Join-Path $package 'steam_api64.dll')
Snapshot $PSCommandPath (Join-Path $inputs 'build_managed_host.ps1')
[IO.File]::WriteAllText((Join-Path $package 'steam_appid.txt'), "480`n", [Text.Encoding]::ASCII)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$manifest.Add([pscustomobject]@{ source = $compiler; snapshot = ''; sha256 = (Get-FileHash -LiteralPath $compiler -Algorithm SHA256).Hash })
$exe = Join-Path $package 'SteamPairHost.exe'
$compileArgs = @('-nologo', '-codepage:65001', '-langversion:5', '-platform:x64', '-target:exe',
    '-reference:System.Web.Extensions.dll', '-main:EtgMultiplayer.SteamPair.PairHost', "-out:$exe") + $compiled
$compileLog = @(& $compiler @compileArgs 2>&1)
$compileExit = $LASTEXITCODE
$compileLog | Out-File -LiteralPath (Join-Path $run 'compile.log') -Encoding UTF8
if ($compileExit -ne 0) { throw ("Compilation failed: $run\compile.log`n" + ($compileLog -join [Environment]::NewLine)) }
$hashes = [ordered]@{}
foreach ($name in @('SteamPairHost.exe', 'steam_api64.dll', 'steam_appid.txt',
    'etgm_steamnet_bridge.dll', 'etgm_steamnet_bridge.dll.build.txt')) {
    $hashes[$name] = (Get-FileHash -LiteralPath (Join-Path $package $name) -Algorithm SHA256).Hash.ToLowerInvariant()
}
$hashes | ConvertTo-Json | Out-File -LiteralPath (Join-Path $package 'package.json') -Encoding UTF8
if ($Test) {
    $testSources = @()
    foreach ($relative in @('etg-test-lab\support\steam-sockets\FakeBridgeExports.cs', 'etg-test-lab\support\steam-pair\SteamPairTests.cs',
        'etg-test-lab\support\steam-pair\QueueStatsFreshnessTests.cs')) {
        $dest = Join-Path $inputs ([IO.Path]::GetFileName($relative))
        Snapshot (Join-Path $project $relative) $dest
        $testSources += $dest
    }
    $testExe = Join-Path $run 'SteamPairTests.exe'
    $args = @('-nologo', '-codepage:65001', '-langversion:5', '-platform:x64', '-target:exe',
        '-reference:System.Web.Extensions.dll', '-main:EtgMultiplayer.SteamPair.PairTests', "-out:$testExe") + $compiled + $testSources
    $testCompileLog = @(& $compiler @args 2>&1)
    $testCompileExit = $LASTEXITCODE
    $testCompileLog | Out-File -LiteralPath (Join-Path $run 'test-compile.log') -Encoding UTF8
    if ($testCompileExit -ne 0) { throw ("Test compilation failed: $run\test-compile.log`n" + ($testCompileLog -join [Environment]::NewLine)) }
    $testLog = @(& $testExe 2>&1)
    $testExit = $LASTEXITCODE
    $testLog | Out-File -LiteralPath (Join-Path $run 'tests.log') -Encoding UTF8
    $testLog | Write-Output
    if ($testExit -ne 0) { throw "Offline tests failed: $run\tests.log" }
}
$manifest | Export-Csv -LiteralPath (Join-Path $run 'inputs.csv') -NoTypeInformation -Encoding UTF8
Write-Output "STEAM_PAIR_PACKAGE $package"
Write-Output 'Built only. No Steam initialization, VM changes or live network tests.'
