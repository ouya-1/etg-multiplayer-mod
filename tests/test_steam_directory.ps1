$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\next-round\steam-directory-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $project 'src\EtgMultiplayerSteamDirectory.cs'
$body = [IO.File]::ReadAllText($source)
$pieces = New-Object System.Collections.Generic.List[string]
$pieces.Add("using System;`nusing System.Collections.Generic;`nusing System.Globalization;`nusing System.Text;`nusing Steamworks;`nnamespace EtgMultiplayer {")
# Match the existing availability tests: execute extracted product methods, not a copy of their logic.
foreach ($name in @('SteamRoomText', 'SteamRoomListing')) {
    $matches = [regex]::Matches($body, '(?ms)^    public (?:static|sealed) class ' + $name + '\s.*?^    \}')
    if ($matches.Count -ne 1) { throw "Type extraction mismatch: $name" }
    $pieces.Add($matches[0].Value)
}
$pieces.Add('public partial class EtgMultiplayerPlugin {')
foreach ($name in @('ReadDirectoryRoom', 'ValidateSteamRoomAuthority', 'IsActualSteamMember')) {
    $pattern = '(?ms)^        private [^\r\n]*\b' + $name + '\('
    if ($name -eq 'IsActualSteamMember') { $pattern += 'CSteamID lobby, string id\)' }
    else { $pattern += '[^\r\n]*\)' }
    $pattern += '.*?^        \}'
    $matches = [regex]::Matches($body, $pattern)
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($matches[0].Value)
}
$pieces.Add('} }')
$extracted = Join-Path $run 'SteamDirectoryProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"), (New-Object Text.UTF8Encoding($false)))
$sources = @(
    (Join-Path $project 'src\EtgMultiplayerProtocol.cs'),
    (Join-Path $project 'src\EtgMultiplayerReliableStream.cs'),
    (Join-Path $project 'src\EtgMultiplayerTransport.cs'),
    (Join-Path $project 'src\EtgMultiplayerSteamLobby.cs'),
    (Join-Path $project 'src\EtgMultiplayerSteamRejoinRules.cs'),
    (Join-Path $PSScriptRoot 'SteamDirectoryTests.cs'),
    $extracted
)
$out = Join-Path $run 'SteamDirectoryTests.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -codepage:65001 `
    -langversion:5 "-out:$out" @sources
if ($LASTEXITCODE -ne 0) { throw 'Steam directory test compilation failed.' }
Get-FileHash -LiteralPath @($sources + @($source, $PSCommandPath)) -Algorithm SHA256 |
    Export-Csv -LiteralPath (Join-Path $run 'source-manifest.csv') -NoTypeInformation
& $out | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Steam directory tests failed. Evidence: $run" }
Write-Output "STEAM_DIRECTORY_EVIDENCE $run"
