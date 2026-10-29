$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/lobby-metrics-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$hashes = [ordered]@{}
foreach ($path in @('src/EtgMultiplayerLobbyMetrics.cs', 'tests/LobbyMetricsTests.cs', 'tests/test_lobby_metrics.ps1')) {
    $name = Split-Path -Leaf $path
    Copy-Item -LiteralPath (Join-Path $root $path) -Destination (Join-Path $out $name)
    $hashes[$path] = (Get-FileHash -LiteralPath (Join-Path $out $name)).Hash
}
$hashes | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'lobby-metrics.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 -codepage:65001 -utf8output `
    -main:EtgMultiplayer.EtgMultiplayerPlugin "-out:$exe" `
    (Join-Path $out 'EtgMultiplayerLobbyMetrics.cs') (Join-Path $out 'LobbyMetricsTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Lobby metrics test compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'Lobby metrics tests failed' }

# Wiring: the lobby layout must call the helpers instead of writing its own numbers (#365, 2026-10-29 960x540).
function Read-Source([string]$name) { [IO.File]::ReadAllText((Join-Path $root ('src\' + $name))) }
$presentation = Read-Source 'EtgMultiplayerLobbyPresentation.cs'
$browser = Read-Source 'EtgMultiplayerBrowserUi.cs'
$panel = Read-Source 'EtgMultiplayerLobbyPanel.cs'
$clock = Read-Source 'EtgMultiplayerClock.cs'
$wiring = @(
    @($presentation, 'label.TextScale = LobbyTextScale(pixels, ', 'label metrics lift bitmap text to 1:1'),
    @($presentation, 'button.TextScale = LobbyTextScale(18f, ', 'button metrics lift bitmap text to 1:1'),
    @($presentation, 'lobbyBadgeSlot = LobbyBadgeSlot(w, h, screenScale);', 'lobby publishes the badge slot'),
    @($presentation, 'LobbyPlace(networkBackButton, w - 112, LobbyTopActionY(screenScale), 76, 44, s);', 'back button clears the clock'),
    @($browser, 'browserSearch.TextScale = LobbyTextScale(18f, ', 'browser search text lifted'),
    @($browser, 'LobbyTopActionY(LobbyScreenScale(s, screen.y, Screen.height)), 220, 44, s);', 'create-room button clears the clock'),
    @($panel, 'LobbyPlace(networkSteamJoinButton, w - 366, LobbyTopActionY(', 'leave-room button clears the clock'),
    # The helper's clock cell must stay the product clock's real cell (y 6..26, user-accepted 2026-10-06).
    @($clock, 'new Rect(Screen.width - 126, 6, 120, 20)', 'system clock cell unchanged')
)
foreach ($item in $wiring) {
    if (-not $item[0].Contains($item[1])) { throw ('Lobby metrics wiring missing: ' + $item[2]) }
}
foreach ($name in @('EtgMultiplayerLobbyPresentation.cs', 'EtgMultiplayerBrowserUi.cs', 'EtgMultiplayerLobbyPanel.cs',
    'EtgMultiplayerFoyerLobby.cs', 'EtgMultiplayerFoyerPresentation.cs')) {
    if ([regex]::IsMatch((Read-Source $name), 'TextScale\s*=\s*\d+f?\s*/\s*Mathf\.Max\(1,')) {
        throw ('Raw pixel/FontSize text scale left in ' + $name + ' (use LobbyTextScale)')
    }
}
Remove-Item -LiteralPath $exe, (Join-Path $out 'EtgMultiplayerLobbyMetrics.cs'), (Join-Path $out 'LobbyMetricsTests.cs'),
    (Join-Path $out 'test_lobby_metrics.ps1')
[ordered]@{ passed = $true; nativeUnityExecution = $false; wiringChecks = $wiring.Count + 1 } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "LOBBY-METRICS PASS $out (offline; visual validation pending)"
