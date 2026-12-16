function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$null = New-Item -ItemType Directory -Force -Path (Join-Path $project 'build')
$out = Join-Path $project 'build\FoyerLobbyRulesTests.exe'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc -nologo -codepage:65001 -langversion:5 -target:exe "-out:$out" `
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerLobbyRules.cs') `
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerDifficultyRules.cs') `
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerDifficultyWire.cs') `
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProtocol.cs') `
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerReliableStream.cs') `
    (Join-Path $PSScriptRoot 'FoyerLobbyRulesTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Foyer lobby test compilation failed.' }
& $out
if ($LASTEXITCODE -ne 0) { throw 'Foyer lobby rules failed.' }

$entryOut = Join-Path $project 'build\TeamEntryWireTests.exe'
& $csc -nologo -codepage:65001 -langversion:5 -target:exe "-out:$entryOut" `
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerTeamEntryWire.cs') `
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProtocol.cs') `
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerReliableStream.cs') `
    (Join-Path $PSScriptRoot 'TeamEntryWireTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Team entry test compilation failed.' }
& $entryOut
if ($LASTEXITCODE -ne 0) { throw 'Team entry wire checks failed.' }

$navigationOut = Join-Path $project 'build\LobbyNavigationTests.exe'
& $csc -nologo -codepage:65001 -langversion:5 -target:exe "-out:$navigationOut" `
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerLobbyNavigation.cs') `
    (Join-Path $PSScriptRoot 'LobbyNavigationTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Lobby navigation test compilation failed.' }
& $navigationOut
if ($LASTEXITCODE -ne 0) { throw 'Lobby navigation checks failed.' }

$mod = Get-Content -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerMod.cs') -Raw
$session = Get-Content -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerSession.cs') -Raw
$foyer = Get-Content -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerFoyerGate.cs') -Raw
$lobby = Get-Content -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerFoyerLobby.cs') -Raw
$browser = Get-Content -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerBrowserUi.cs') -Raw
$menu = Get-Content -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerMenu.cs') -Raw
$rules = Get-Content -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerLobbyRules.cs') -Raw
$floors = Get-Content -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerFloors.cs') -Raw
$identity = Get-Content -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerIdentity.cs') -Raw
$steam = Get-Content -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerSteamDirectory.cs') -Raw
$build = Get-Content -LiteralPath (Join-Path $project 'build_and_run.ps1') -Raw
foreach ($check in @(
    @($mod, 'internal void OnSessionStartPressed\(\)\s*\{\s*RequestLobbyStart\(\)'),
    @($mod, 'TickFoyerLobby\(dt\)'),
    @($mod, 'DrawLobbyLoadNotice\(\)'),
    @($mod, 'FoyerLobbyRules\.ValidateShape\(data, ProtocolRevision\)'),
    @($session, 'type == MsgLobbyReady'),
    @($session, 'type == MsgLobbyState'),
    @($session, 'type == MsgLobbyAck'),
    @($session, 'type == MsgLobbyFoyerReady'),
    @($session, 'type == MsgLobbyKick'),
    @($session, 'type == MsgLobbyGameplayBegin'),
    @($floors, 'TickLobbyLoadBarrier\(\)'),
    @($floors, 'ReleaseLobbyLoadInput\(\)'),
    @($identity, 'lobbyRemovedIdentities\.Contains\(identity\)'),
    @($identity, 'peer\.loadedFloor = 0;'),
    @($steam, 'lobbyRemovedSteamIds\.Contains\(id\)'),
    @($lobby, 'member\.participantId != expectedIdentity'),
    @($lobby, 'ReleaseDepartedSeat\(member, "lobby-removed"\)'),
    @($lobby, 'FoyerLobbyRules\.CanCommit'),
    @($browser, 'SelectBrowserRow'),
    @($browser, 'SelectedBrowserRoom'),
    @($browser, 'browserSearchDueAt'),
    @($browser, 'directoryStale'),
    @($menu, 'EnsureBrowserControls\(\)'),
    @($menu, 'TickSteamCreatePage\(\)'),
    @($menu, 'PanelLayoutScale\('),
    @($rules, 'RulesValid\('),
    @($lobby, 'lobbyRules = FoyerLobbyRules\.DefaultRules;'),
    @($lobby, 'byte assembled = FoyerAssemblyMask\(\);'),
    @($lobby, 'FoyerAssemblyMask\(\) == lobbyMembers'),
    @($lobby, 'state\[144\] = lobbyRules;'),
    @($lobby, 'DifficultyRulesWire\.Write\(state,\s*148,'),
    @($lobby, 'WriteFoyerLobbyWire\(state,\s*180,\s*lobbyConfigRevision\)'),
    @($lobby, 'WriteFoyerLobbyWire\(packet,\s*16,\s*lobbyConfigRevision\)'),
    @($lobby, 'if\s*\(!FoyerLobbyRules\.ReadyMatchesConfig\(packet,\s*lobbyConfigRevision\)\)\s*return;'),
    @($lobby, 'BitConverter\.ToUInt32\(packet,\s*180\)'),
    @($menu, 'PauseRoomExitPrefix\('),
    @($menu, 'ExitToMainMenuButton\.Text = hosting && !IsClient'),
    @($menu, 'LeaveMultiplayerToMainMenu\('),
    @($menu, 'ApplyNetworkMenuTextScale\('),
    @($menu, 'ChangeSteamVisibility\(SteamRoomVisibility\.'),
    @($session, 'TryHoldLobbySeat\(expired\[i\], old\)'),
    @($lobby, 'LobbyReconnectHoldSeconds'),
    @($lobby, 'UpdateLobbyHolds\(\)'),
    @($lobby, 'ReleaseLobbyHold\(expired\[i\]\)'),
    @($lobby, 'LobbyExclusiveWorkClear\(\)'),
    @($lobby, 'LobbyBindingsValid\(\)'),
    @($lobby, 'NoteLobbyEvent\('),
    @($lobby, 'private void HideFoyerLobby\(\)\s*\{\s*ReleaseFoyerLobbyInput\(\);'),
    @($identity, 'ClearLobbyHoldAndResend\(peer\.assignedSlot\)'),
    @($mod, '!LobbySeatHeld\(s\)'),
    @($session, 'MaxLobbyCharacterIdentity'),
    @($session, 'RejectReasonProtocol'),
    @($identity, 'protocolMismatchRejects\+\+'),
    @($steam, 'SteamVisibilityChangeAvailable\(\)'),
    @($steam, 'directoryRevision\+\+'),
    @($build, 'spriteResources')
)) {
    if ($check[0] -notmatch $check[1]) { throw "Lobby integration guard failed: $($check[1])" }
}
$gate = [regex]::Match($foyer, 'private void TickFoyerGate\(float dt\).*?(?=private void DrawAssemblyHint)', 'Singleline').Value
if (-not $gate -or $gate -notmatch 'RequestLobbyStart\(\)' -or $gate -notmatch 'required >= 2') {
    throw 'Native foyer assembly no longer reaches the guarded lobby start.'
}
if ($gate -match 'OnSessionStartPressed\(') { throw 'Foyer door bypasses lobby start gate.' }
$tick = [regex]::Match($lobby, 'private void TickFoyerLobby\(float dt\).*?(?=private void HideFoyerLobby)', 'Singleline').Value
if (-not $tick -or $tick -notmatch 'HideFoyerLobby\(\)') {
    throw 'Native foyer must retire the old floating panel.'
}
if ($tick -match '(EnsureFoyerLobby|LayoutFoyerLobby|HoldFoyerLobbyInput|SelectNextLobbyCharacter|ToggleLobbyRules)\(') {
    throw 'Native foyer tick still depends on the old floating panel or its commands.'
}
Write-Output 'FOYER_LOBBY_INTEGRATION PASS native assembly, default duplicates, no floating-panel dependency, pause-room exit'
& (Join-Path $PSScriptRoot 'test_heartbeat_pose.ps1')
