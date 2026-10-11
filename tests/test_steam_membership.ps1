$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\next-round\steam-membership-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$out = Join-Path $run 'SteamMembershipTests.exe'
$sources = @(
    (Join-Path $project 'src\EtgMultiplayerTransport.cs'),
    (Join-Path $project 'src\EtgMultiplayerSteamLobby.cs'),
    (Join-Path $project 'src\EtgMultiplayerSteamParticipantBindings.cs'),
    (Join-Path $project 'src\EtgMultiplayerSteamRejoinRules.cs'),
    (Join-Path $PSScriptRoot 'SteamMembershipTests.cs')
)
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -codepage:65001 `
    -langversion:5 -target:exe "-out:$out" @sources
if ($LASTEXITCODE -ne 0) { throw 'Steam membership test compilation failed.' }
Get-FileHash -LiteralPath $sources -Algorithm SHA256 |
    Export-Csv -LiteralPath (Join-Path $run 'source-manifest.csv') -NoTypeInformation
& $out | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Steam membership tests failed. Evidence: $run" }
Write-Output "STEAM_MEMBERSHIP_EVIDENCE $run"
