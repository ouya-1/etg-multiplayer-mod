#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current'
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = Split-Path -Parent $PSScriptRoot
$baseline = 'b245760cb5c4e2a48d1832547f32e4a3a26c0283'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Out must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Out must be a fresh direct TEMP child.'
}
function Product([string]$File) {
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $project $File)) }
    $lines = & git -C $project show ($baseline + ':' + $File)
    if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline $File" }
    return $lines -join "`n"
}
function Extract([string]$File, [string]$Method) {
    $source = Product $File
    $matches = [regex]::Matches($source, '(?ms)^        private (?:static )?void ' + $Method + '\([^)]*\)\s*\{.*?^        \}')
    if ($matches.Count -ne 1) { throw "Expected one method: $File $Method" }
    return $matches[0].Value
}
$accept = Extract 'src/EtgMultiplayerVitals.cs' 'AcceptPlayerVitals'
$parseItems = Extract 'src/EtgMultiplayerScoreboard.cs' 'ApplyCardItemsText'
$limit = [regex]::Match((Product 'src/EtgMultiplayerCombat.cs'), '(?m)^        private const int StatsMaxCardItems = \d+;').Value
if (-not $limit) { throw 'Missing product StatsMaxCardItems.' }
$source = "using System; using System.Collections.Generic; using System.Globalization; using UnityEngine;`n" +
    "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    $limit + "`n" + $accept + "`n" + $parseItems + "`n} }"
$null = New-Item -ItemType Directory -Path $Out
$productFile = Join-Path $Out 'VitalsEquipmentProduct.cs'
$fixtureFile = Join-Path $Out 'VitalsEquipmentTests.cs'
$exe = Join-Path $Out 'VitalsEquipmentTests.exe'
[IO.File]::WriteAllText($productFile, $source)
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'VitalsEquipmentTests.cs') -Destination $fixtureFile
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" $productFile $fixtureFile 2>&1 |
    Set-Content -LiteralPath (Join-Path $Out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Vitals fixture compilation failed: $Out" }
$result = @(& $exe)
$testExit = $LASTEXITCODE
$result | Set-Content -LiteralPath (Join-Path $Out 'test.log')
$result
if ($Control -eq 'Baseline') {
    if ($testExit -ne 1 -or $result.Count -ne 1 -or $result[0] -cne 'FAIL: same-sequence equipment updates parsed card items') {
        throw "Baseline did not expose the equipment regression: $Out"
    }
    "EXPECTED_BASELINE_REGRESSION: $Out"
} else {
    if ($testExit -ne 0 -or $result.Count -ne 1 -or $result[0] -notmatch '^PASS VITALS_EQUIPMENT checks=\d+$') {
        throw "Vitals equipment regression failed: $Out"
    }
    "PASS_OFFLINE: $Out"
}
