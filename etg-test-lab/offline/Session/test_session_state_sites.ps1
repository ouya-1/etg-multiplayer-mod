#requires -Version 7.3
param([ValidateSet(0)][int]$ExpectWrites = 0)
. (Join-Path $PSScriptRoot 'session_authority_guard.ps1')

$expectedCalls = @{
    'Mod.ParseArgs' = 'EnableAutoHost'
    'ModNetworkHeartbeat.StartListen' = 'LeaveSessionFlags'
    'Floors.BeginHostFloor' = 'PublishHostFloor'
    'Floors.ApplyRecoveryFloor' = 'AcceptClientEpoch ResetLocalFloor PublishClientFloor'
    'HostContinuation.BeginHostContinuation' = 'InstallEpoch RestoreHost RestoreHostFloors'
    'ModSessionFloorBridge.StartSession' = 'InstallEpoch ResetHostFloorCounter PublishSessionStart ResetLocalFloor'
    'ModSessionFloorBridge.ResetLocalSessionState' = 'LeaveSessionFlags ClearFloors ReleaseSlot'
    'FoyerGate.RetireRunForFoyer' = 'RetireRunFlags ClearFloors'
    'Menu.BeginClientConnection' = 'PrepareJoin'
    'Menu.StartHostSession' = 'OpenHostLobby'
    'Session.ClearSessionFromMenu' = 'ReleaseSlot'
    'Reconnect.ResetCurrentClientForReconnect' = 'ReleaseSlot'
    'Reconnect.ResetUnstartedClientForRebind' = 'ReleaseSlot'
    'Session.ApplyAdmittedSlot' = 'AssignSlot'
    'Session.ClearPeerState' = 'ReleaseSlot'
    'Session.DropConnection' = 'ReleaseSlot'
    'Session.AcceptSessionControl' = 'AcceptClientEpoch ResetLocalFloor PublishClientFloor'
    'SteamBridge.CompleteSteamClientBinding' = 'PrepareJoin'
    'SteamBridge.BeginSteamClientSession' = 'PrepareJoin'
    'SteamBridge.BeginSteamHostSession' = 'OpenHostLobby'
}

Assert-SessionSites (New-TestInputIndex -SourceDirectory $src) $expectedCalls
$offlineCalls = $expectedCalls.Clone()
foreach ($key in $expectedCalls.Keys) { if ($key -clike 'Mod*') { $offlineCalls.Remove($key) } }
Assert-SessionSites (New-TestInputIndex -SourceDirectory $src -Defines ETGM_DIFFICULTY_OFFLINE_TEST) $offlineCalls
$count = ($expectedCalls.Values -split ' ').Count
"PASS session sites: fields=0 readOnlyAliases=$($names.Count) offlineAliases=1 writes=0 bridges=0 commands=$count callers=$($expectedCalls.Count) control=$($probe.Count)"
