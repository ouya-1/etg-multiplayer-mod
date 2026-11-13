param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [switch]$ExpectRegression
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not $Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a new TEMP directory.' }
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $Out
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; nativeExecution = $false;
    boundary = 'Actual room builder, receive boundary and complete room tick are sliced from the selected source. Unity, Minimap, player, item qualification/random roll, room lookup/visibility, permanent-secret classification, readiness, transport and floor cleanup are explicit CLR stand-ins; no game assembly is executed.' }
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using Dungeonator; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
$rooms = [IO.File]::ReadAllText((Join-Path $Source 'EtgMultiplayerRooms.cs'))
foreach ($method in @('BuildRoomStatePacket', 'HandleRoomState', 'NetworkRoomKey', 'TickNetworkRooms')) {
    $matches = [regex]::Matches($rooms, '(?ms)^        private [^\r\n]*\b' + $method + '\([^{}]*\)[^{}]*\{.*?^        \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $method" }
    $pieces.Add($matches[0].Value)
}
$pieces.Add('} }')
$slice = Join-Path $Out 'MapKnowledgeMethods.cs'
[IO.File]::WriteAllText($slice, ($pieces -join "`r`n"), [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $Out 'MapKnowledgeTests.exe'
$arguments = @('/nologo', '/utf8output', '/codepage:65001', '/langversion:5', "/out:$executable", $slice,
    (Join-Path $Source 'EtgMultiplayerProtocol.cs'), (Join-Path $Source 'EtgMultiplayerReliableStream.cs'),
    (Join-Path $PSScriptRoot 'MapKnowledgeTests.cs'))
$result.compileCommand = @($compiler) + $arguments
$compile = @(& $compiler @arguments 2>&1)
$result.compileExit = $LASTEXITCODE
[IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
if ($result.compileExit -eq 0) {
    [string[]]$testArguments = if ($ExpectRegression) { @('baseline') } else { @() }
    $output = @(& $executable @testArguments 2>&1)
    $result.testExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out 'test.log'), [string[]]$output, [Text.UTF8Encoding]::new($false))
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    $result.expectedRegression = $ExpectRegression.IsPresent
    if ($result.testExit -eq 0 -and (($ExpectRegression -and $result.failures.Count -gt 0) -or (-not $ExpectRegression -and $result.failures.Count -eq 0))) {
        $result.status = if ($ExpectRegression) { 'EXPECTED_REGRESSION_OFFLINE' } else { 'PASS_OFFLINE_NOT_NATIVE' }
    }
}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
if ($result.status -eq 'INCOMPLETE') { throw 'Map knowledge fixture failed; see result.json and logs.' }
Write-Output ("MAP_KNOWLEDGE checks={0} failures={1} out={2}" -f $result.checks, $result.failures.Count, $Out)
