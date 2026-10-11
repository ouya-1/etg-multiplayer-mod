param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\steam-review-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build')) + '\'
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be inside project/build.' }
if (Test-Path -LiteralPath $out) { throw 'Output exists, refusing overwrite.' }
$null = New-Item -ItemType Directory -Path $out
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64/v4.0.30319/csc.exe'
$transport = Join-Path $project 'src/EtgMultiplayerTransport.cs'
$lobby = Join-Path $project 'src/EtgMultiplayerSteamLobby.cs'
$realTransport = Join-Path $project 'src/EtgMultiplayerSteamTransport.cs'
$baselineTests = Join-Path $project 'tests/R13ContractTests.cs'
$baselineMain = Join-Path $project 'tests/R13ContractMain.cs'
$fixture = Join-Path $PSScriptRoot 'SteamReviewCounterexamples.cs'

# Source-to-source extraction of complete methods, not a hand-written reimplementation.
# The closing-brace indentation is part of this repository's current method formatting.
$selected = [ordered]@{
    'src/EtgMultiplayerSteamBridge.cs' = @(
        'OnSteamP2PSessionRequest', 'OnSteamP2PSessionConnectFail', 'TickSteamReconnect',
        'BeginSteamJoinLobby', 'OnSteamLobbyEnter', 'OnSteamLobbyCreated'
    )
    'src/EtgMultiplayerMod.cs' = @('UseSteamTransport')
}
$pieces = New-Object System.Collections.Generic.List[string]
$pieces.Add("using System;`nusing System.Globalization;`nusing Steamworks;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {")
foreach ($file in $selected.Keys) {
    $body = [IO.File]::ReadAllText((Join-Path $project $file))
    foreach ($name in $selected[$file]) {
        $pattern = '(?ms)^        (?:private|public) [^\r\n]*\b' + [regex]::Escape($name) + '\([^\r\n]*\).*?^        \}'
        $matches = [regex]::Matches($body, $pattern)
        if ($matches.Count -ne 1) { throw "Expected exactly one method: $file $name" }
        $pieces.Add($matches[0].Value)
    }
}
$pieces.Add('} }')
$extracted = Join-Path $out 'ExtractedProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"), (New-Object Text.UTF8Encoding($false)))

$baselineExe = Join-Path $out 'ExistingR13.exe'
& $compiler -nologo -langversion:5 -codepage:65001 -target:exe "-out:$baselineExe" $transport $lobby $baselineTests $baselineMain
if ($LASTEXITCODE -ne 0) { throw 'Baseline compile failed.' }
$log = @(& $baselineExe $out)
$baselineExit = $LASTEXITCODE
$log | Out-File -LiteralPath (Join-Path $out 'baseline-output.txt') -Encoding utf8
$log | Select-Object -Last 2
if ($baselineExit -ne 0) { throw 'Existing R13 contracts failed.' }

$exe = Join-Path $out 'SteamReview.exe'
& $compiler -nologo -langversion:5 -codepage:65001 -target:exe "-out:$exe" $transport $lobby $realTransport $fixture $extracted
if ($LASTEXITCODE -ne 0) { throw 'Counterexample compile failed.' }
$witnesses = @(& $exe)
$reviewExit = $LASTEXITCODE
$witnesses | Out-File -LiteralPath (Join-Path $out 'review-output.txt') -Encoding utf8
$witnesses | ForEach-Object { Write-Output $_ }
$inputs = @($transport, $lobby, $realTransport, $fixture, $baselineTests, $baselineMain, $PSCommandPath)
foreach ($file in $selected.Keys) { $inputs += Join-Path $project $file }
$inputs | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding utf8
[pscustomobject]@{
    baselineAssertions = @($log | Where-Object { $_ -match '^PASS ' }).Count
    baselineExit = $baselineExit
    witnessesReproduced = @($witnesses | Where-Object { $_ -match '^REPRODUCED ' }).Count
    witnessExit = $reviewExit
    evidence = 'Offline source tests; fake SDK; no installed product or real Steam verification.'
    output = $out
} | ConvertTo-Json | Out-File -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "STEAM_REVIEW_OUTPUT $out"
if ($reviewExit -ne 0) { throw 'One or more witnesses were not reproduced; inspect source changes.' }
