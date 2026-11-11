param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Output directory must be fresh' }
New-Item -ItemType Directory -Path $output | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $output 'BelloReactionTests.exe'
$protocol = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerProtocol.cs'))
$revision = [regex]::Match($protocol, 'public const byte Revision = (\d+);')
if (-not $revision.Success) { throw 'Missing product protocol revision' }
$protocolSource = Join-Path $output 'BelloProtocol.cs'
[IO.File]::WriteAllText($protocolSource, 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private const byte ProtocolRevision = ' + $revision.Groups[1].Value + '; } }')
$sources = @('src/EtgMultiplayerBelloReaction.cs', 'src/EtgMultiplayerBelloReactionWire.cs', 'tests/BelloReactionTests.cs') |
    ForEach-Object { Join-Path $project $_ }
$compile = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$executable" @sources $protocolSource 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
[IO.File]::WriteAllLines((Join-Path $output 'compile.log'), $compile)
$testExit = $null
$results = @()
if ($compileExit -eq 0) {
    $results = @(& $executable 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
}
[IO.File]::WriteAllLines((Join-Path $output 'tests.log'), $results)
$apiCompileExit = $null
if ($compileExit -eq 0 -and $testExit -eq 0) {
    $game = Split-Path -Parent $project
    $managed = Join-Path $game 'EtG_Data/Managed'
    $references = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
        'Assembly-CSharp-firstpass.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll', 'PlayMaker.dll') |
        ForEach-Object { '-r:' + (Join-Path $managed $_) }
    $references += '-r:' + (Join-Path $game 'BepInEx/core/0Harmony.dll')
    $api = @(& $compiler -noconfig -nologo -utf8output -codepage:65001 -langversion:5 -nostdlib+ -target:library `
        "-out:$output/BelloReactionRealApi.dll" @references $sources[0] $sources[1] $protocolSource `
        (Join-Path $PSScriptRoot 'BelloReactionRealApi.cs') 2>&1 | ForEach-Object { "$_" })
    $apiCompileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $output 'api-compile.log'), $api)
    $api
}
[ordered]@{ productSources=$sources; compileExit=$compileExit; testExit=$testExit; apiCompileExit=$apiCompileExit;
    nativeUnityExecution=$false; scope='Actual Bello product source with native surface doubles; not native acceptance' } |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
$compile
$results
if ($compileExit -ne 0 -or $testExit -ne 0 -or $apiCompileExit -ne 0) { exit 1 }
