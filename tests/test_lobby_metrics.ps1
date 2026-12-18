param([string]$Root = (Split-Path -Parent $PSScriptRoot), [string]$Out = '')
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
if (-not [IO.Path]::IsPathFullyQualified($Root)) { throw 'ROOT_MUST_BE_ABSOLUTE' }
$root = (Resolve-Path -LiteralPath $Root).Path
# Isolated workers can redirect the same guarded, unique output to their process TEMP.
$outputParent = if ($env:ETGM_TEST_TEMP_OUTPUT -ceq '1') {
    [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())
} else { Join-Path $root 'build' }
$out = if ($Out) {
    if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'OUT_MUST_BE_ABSOLUTE' }
    [IO.Path]::GetFullPath($Out).TrimEnd('\', '/')
} else { Join-Path $outputParent ('lobby-metrics-' + [Guid]::NewGuid().ToString('N')) }
if ([IO.Path]::GetDirectoryName($out) -ine $outputParent) { throw 'OUT_MUST_BE_A_UNIQUE_OUTPUT_SUBDIRECTORY' }
if (Test-Path -LiteralPath $out) { throw 'OUT_ALREADY_EXISTS' }
$owner = $null
function Assert-OutputOwnership {
    for ($ancestor = $out; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if ($null -ne $owner -or (Test-Path -LiteralPath $ancestor)) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Output ancestor is a reparse point: $ancestor"
            }
        }
    }
    if ($null -ne $owner -and (Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'Output owner changed.' }
}
Assert-OutputOwnership
$null = New-Item -ItemType Directory -Path $outputParent -Force
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$generated = [Collections.Generic.List[string]]::new()
$retired = [Collections.Generic.List[string]]::new()
$inputPaths = @((Resolve-EtgmSrc $root 'EtgMultiplayerLobbyMetrics.cs'), (Join-Path $root 'tests/LobbyMetricsTests.cs'), (Join-Path $root 'tests/test_lobby_metrics.ps1'),
    (Resolve-EtgmSrc $root 'EtgMultiplayerLobbyPresentation.cs'), (Resolve-EtgmSrc $root 'EtgMultiplayerBrowserUi.cs'), (Resolve-EtgmSrc $root 'EtgMultiplayerLobbyPanel.cs'),
    (Resolve-EtgmSrc $root 'EtgMultiplayerLifecycle.cs'), (Resolve-EtgmSrc $root 'EtgMultiplayerClock.cs'), (Resolve-EtgmSrc $root 'EtgMultiplayerHudCorner.cs'),
    (Resolve-EtgmSrc $root 'EtgMultiplayerHudCornerAvoidance.cs'), (Resolve-EtgmSrc $root 'EtgMultiplayerHud.cs'), (Resolve-EtgmSrc $root 'EtgMultiplayerFoyerLobby.cs'))
$result = [ordered]@{
    passed = $false; status = 'blocked'; error = $null; candidateCommit = $null
    sourceRoot = $root; output = $out; inputPaths = $inputPaths
    compileExitCode = $null; testExitCode = $null; wiringChecks = 0
    nativeUnityExecution = $false; suiteStatus = $null; retiredGeneratedFiles = $retired
    cleanup = [ordered]@{ status = 'pending'; error = $null }
}
try {
    $result.candidateCommit = (& git -C $root rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Candidate commit unavailable' }
    foreach ($path in @((Resolve-EtgmSrc $root 'EtgMultiplayerLobbyMetrics.cs'), (Join-Path $root 'tests/LobbyMetricsTests.cs'), (Join-Path $root 'tests/test_lobby_metrics.ps1'))) {
        $name = Split-Path -Leaf $path
        $copy = Join-Path $out $name
        $generated.Add($copy)
        Copy-Item -LiteralPath $path -Destination $copy
    }
    $exe = Join-Path $out 'lobby-metrics.exe'
    $generated.Add($exe)
    $result.status = 'failed'
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 -codepage:65001 -utf8output `
        -main:EtgMultiplayer.LobbyMetricsTests "-out:$exe" `
        (Join-Path $out 'EtgMultiplayerLobbyMetrics.cs') (Join-Path $out 'LobbyMetricsTests.cs') 2>&1 |
        Tee-Object -FilePath (Join-Path $out 'compile.log')
    $result.compileExitCode = $LASTEXITCODE
    if ($result.compileExitCode -ne 0) { throw 'Lobby metrics test compile failed' }
    & $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'result.log')
    $result.testExitCode = $LASTEXITCODE
    if ($result.testExitCode -ne 0) { throw 'Lobby metrics tests failed' }

    # Wiring: the lobby layout must call the helpers instead of writing its own numbers (#365, 2026-10-29 960x540).
    function Read-Source([string]$name) { [IO.File]::ReadAllText((Resolve-EtgmSrc $root $name)) }
    $presentation = Read-Source 'EtgMultiplayerLobbyPresentation.cs'
    $browser = Read-Source 'EtgMultiplayerBrowserUi.cs'
    $panel = Read-Source 'EtgMultiplayerLobbyPanel.cs'
    $lifecycle = Read-Source 'EtgMultiplayerLifecycle.cs'
    $clock = Read-Source 'EtgMultiplayerClock.cs'
    $corner = Read-Source 'EtgMultiplayerHudCorner.cs'
    $hud = Read-Source 'EtgMultiplayerHud.cs'
    $avoidance = Read-Source 'EtgMultiplayerHudCornerAvoidance.cs'
    $wiring = @(
        @($presentation, 'label.TextScale = LobbyMetrics.LobbyTextScale(pixels, ', 'label metrics lift bitmap text to 1:1'),
        @($presentation, 'button.TextScale = LobbyMetrics.LobbyTextScale(18f, ', 'button metrics lift bitmap text to 1:1'),
        @($presentation, 'host.SetBadgeSlot(LobbyMetrics.LobbyBadgeSlot(w, h, screenScale));', 'lobby publishes the badge slot'),
        @($lifecycle, 'internal void SetBadgeSlot(UnityEngine.Rect slot) { owner.versionBadgeTailState.LobbySlot = slot; }', 'lobby port writes the badge slot'),
        @($presentation, 'LobbyPlace(host.Back, w - 112, LobbyMetrics.LobbyTopActionY(screenScale), 76, 44, s);', 'back button clears the clock'),
        @((Read-Source 'EtgMultiplayerBackgroundInputGuard.cs'), 'RoomBrowserPresentation.LayoutBrowser(new RoomBrowserHost(this), page, width, screen, s);', 'browser layout forwards the host and dimensions'),
        @($browser, 'BrowserControlsManager controls = host.Controls;', 'browser uses host controls'),
        @($browser, 'controls.Search.TextScale = LobbyMetrics.LobbyTextScale(18f, controls.Search.Font.FontSize, RoomBrowserNative.PixelsPerUnit(controls.Search));', 'browser search text lifted'),
        @($browser, 'LobbyMetrics.LobbyTopActionY(LobbyMetrics.LobbyScreenScale(s, screen.y, Screen.height)), 220, 44, s);', 'create-room button clears the clock'),
        @($panel, 'LobbyBoardPort.LobbyPlace(boardPort.networkSteamJoinButton, w - 366, LobbyMetrics.LobbyTopActionY(', 'leave-room button clears the clock'),
        # #389 keeps the default cell and shifts it only to clear the native corner UI.
        @(($clock -replace '\s+', ' '), 'Rect bounds = new Rect(Screen.width - HudCornerGeometry.HudClockLeftInset, HudCornerGeometry.HudClockTop + versionBadgeTailState.hudCornerShift, HudCornerGeometry.HudClockWidth, HudCornerGeometry.HudClockHeight);', 'system clock uses the shared cell and corner shift'),
        @($clock, 'GUI.DrawTexture(bounds, Texture2D.whiteTexture);', 'clock background uses the shared bounds'),
        @($clock, 'GUI.Label(bounds, clockTailState.systemClockText, systemClockStyle);', 'clock text uses the shared bounds'),
        @($corner, 'internal const float HudClockLeftInset = 126f;', 'clock left inset unchanged'),
        @($corner, 'internal const float HudClockWidth = 120f;', 'clock width unchanged'),
        @($corner, 'internal const float HudClockHeight = 20f;', 'clock height unchanged'),
        @($corner, 'internal const float HudClockTop = 6f;', 'clock default top unchanged'),
        @($avoidance, 'HudCornerGeometry.HudCornerCrowded(', 'leaf overlap uses shared geometry'),
        @($avoidance, 'HudCornerGeometry.HudCornerShiftFor(', 'native shift uses shared geometry'),
        @($corner, 'if (!crowded) return 0f;', 'uncrowded corner keeps zero shift')
    )
    foreach ($name in @('HudClockLeftInset', 'HudClockWidth', 'HudClockHeight', 'HudClockTop', 'HudBadgeGap', 'HudBadgeHeight', 'HudCornerGap')) {
        $consumer = if ($name -like 'HudClock*') { $clock } else { $hud }
        $wiring += ,@($consumer, ("HudCornerGeometry.{0}" -f $name), "$name comes directly from shared geometry")
    }
    foreach ($item in $wiring) {
        if (-not $item[0].Contains($item[1])) { throw ('Lobby metrics wiring missing: ' + $item[2]) }
    }
    foreach ($name in @('EtgMultiplayerLobbyPresentation.cs', 'EtgMultiplayerBrowserUi.cs', 'EtgMultiplayerLobbyPanel.cs',
        'EtgMultiplayerFoyerLobby.cs')) {
        if ([regex]::IsMatch((Read-Source $name), 'TextScale\s*=\s*\d+f?\s*/\s*Mathf\.Max\(1,')) {
            throw ('Raw pixel/FontSize text scale left in ' + $name + ' (use LobbyMetrics.LobbyTextScale)')
        }
    }
    $result.wiringChecks = $wiring.Count + 1
    $result.status = 'passed'
} catch {
    $result.error = $_.Exception.Message
    if ($null -eq $result.compileExitCode) { $result.status = 'blocked' }
} finally {
    $result.suiteStatus = $result.status
    $outputOwned = $false
    try {
        Assert-OutputOwnership
        $outputOwned = $true
        $temporary = [Collections.Generic.List[string]]::new()
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName($path) -ine $out) { throw "Generated file is outside output: $path" }
            if (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path -Force
                if (($item.Attributes -band ([IO.FileAttributes]::Directory -bor [IO.FileAttributes]::ReparsePoint)) -or
                    (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Generated file owner/path changed: $path" }
                $temporary.Add($path)
            }
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'An output consumer is still active.' }
        foreach ($path in $temporary) {
            Remove-Item -LiteralPath $path -Force -Confirm:$false
            $retired.Add([IO.Path]::GetFileName($path))
        }
        $result.cleanup.status = 'completed'
    } catch {
        $result.cleanup.status = 'blocked'
        $result.cleanup.error = $_.Exception.Message
        if ($result.status -eq 'passed') { $result.status = 'blocked' }
    }
    $result.passed = $result.status -eq 'passed'
    $resultJson = $result | ConvertTo-Json -Depth 6
    if ($outputOwned) {
        [IO.File]::WriteAllText((Join-Path $out 'result.json'), $resultJson, [Text.UTF8Encoding]::new($false))
    } else { Write-Output $resultJson }
}
Write-Output "LOBBY-METRICS $($result.status) $out (offline; visual validation pending)"
if ($result.status -ne 'passed') { exit 1 }
