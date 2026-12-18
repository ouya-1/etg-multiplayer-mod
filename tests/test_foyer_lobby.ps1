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
# Each invocation owns its compiler output; the shared product build directory is untouched.
$run = (New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('etgm-foyer-' + [guid]::NewGuid().ToString('N')))).FullName
try {
$out = Join-Path $run 'FoyerLobbyRulesTests.exe'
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

$entryOut = Join-Path $run 'TeamEntryWireTests.exe'
& $csc -nologo -codepage:65001 -langversion:5 -target:exe "-out:$entryOut" `
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerTeamEntryWire.cs') `
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProtocol.cs') `
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerReliableStream.cs') `
    (Join-Path $PSScriptRoot 'TeamEntryWireTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Team entry test compilation failed.' }
& $entryOut
if ($LASTEXITCODE -ne 0) { throw 'Team entry wire checks failed.' }

$navigationOut = Join-Path $run 'LobbyNavigationTests.exe'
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
$floorBridge = Get-Content -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerModSessionFloorBridge.cs') -Raw
$packetSession = Get-Content -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerPacketSession.cs') -Raw
$networkHeartbeat = Get-Content -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerModNetworkHeartbeat.cs') -Raw
$admission = Get-Content -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerWireSessionAdmissionIdentityCore.cs') -Raw
$build = Get-Content -LiteralPath (Join-Path $project 'build_and_run.ps1') -Raw
foreach ($check in @(
    @($floorBridge, 'internal void OnSessionStartPressed\(\)\s*\{\s*RequestLobbyStart\(\)'),
    @($mod, 'TickFoyerLobby\(dt\)'),
    @($mod, 'DrawLobbyLoadNotice\(\)'),
    @($packetSession, 'FoyerLobbyRules\.ValidateShape\(PacketInput\.Exact\(data, offset, length\), ProtocolRevision\)'),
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
    @($networkHeartbeat, '!LobbySeatHeld\(s\)'),
    @($session, 'MaxLobbyCharacterIdentity'),
    @($session, 'RejectReasonProtocol'),
    @($identity, 'wireAdmission\.RejectProtocolMismatch\(\);\s*SendTo\(BuildPacket\(MsgReject'),
    @($admission, 'void RejectProtocolMismatch\(\)\s*\{\s*protocolMismatchRejects\+\+;\s*\}'),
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
# The legacy child chooses its build directory relative to the script. Stage its
# unmodified entry point, fixture and exact production inputs under our private root.
$childTests = (New-Item -ItemType Directory -Path (Join-Path $run 'tests')).FullName
$childSrc = (New-Item -ItemType Directory -Path (Join-Path $run 'src')).FullName
foreach ($leaf in 'test_heartbeat_pose.ps1','HeartbeatPoseTests.cs') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $leaf) -Destination $childTests
}
foreach ($leaf in 'Session','Mod','FoyerGate','Exits','Combat','LobbyRules','Transport') {
    Copy-Item -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') ("EtgMultiplayer" + $leaf + ".cs")) -Destination $childSrc
}
$null = New-Item -ItemType Directory -Path (Join-Path $run 'build')
& (Join-Path $childTests 'test_heartbeat_pose.ps1')
} finally {
    Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction Stop
}
