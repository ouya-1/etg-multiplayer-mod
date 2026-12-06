#requires -Version 7
# Offline regression test for LAN + Steam Hybrid Transport and Same-Floor Mid-Run Hot-Join.
param([string]$SourceRevision)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Read-Product([string]$name) {
    if (-not $SourceRevision) { return [IO.File]::ReadAllText((Join-Path $project "src/$name.cs")) }
    $lines = & git -C $project show "${SourceRevision}:src/$name.cs"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read $name at $SourceRevision" }
    $lines -join "`n"
}

$midRunTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product 'EtgMultiplayerMidRunJoin'))
$midRunRoot = $midRunTree.GetRoot()
$midRunNamespace = $midRunRoot.Members | Where-Object { $_.Name.ToString() -ceq 'EtgMultiplayer' }
$midRunTypes = foreach ($typeName in @('MidRunCatchUpPackage', 'MidRunJoinRules')) {
    $t = @($midRunNamespace.Members | Where-Object { $_.Identifier.ValueText -ceq $typeName })
    if ($t.Count -ne 1) { throw "Expected one EtgMultiplayer.$typeName, found $($t.Count)" }
    $t[0].ToString()
}

$units = @(
    (Read-Product 'EtgMultiplayerTransport'),
    (Read-Product 'EtgMultiplayerProtocol'),
    (Read-Product 'EtgMultiplayerReliableStream'),
    (Read-Product 'EtgMultiplayerHybridTransport'),
    (Read-Product 'EtgMultiplayerSteamLobby'),
    (Read-Product 'EtgMultiplayerSteamRejoinRules'),
    ('using System; namespace EtgMultiplayer { ' + ($midRunTypes -join "`n") + ' }'),
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'HybridTransportAndMidRunJoinTests.cs'))
)
$options = @('/nowarn:0649,0414,0169,0108')
if (-not $SourceRevision -or $units[0].Contains('interface ILanDrainReceive')) {
    $units += Read-Product 'EtgMultiplayerUdpTransport'
    $options += '/define:HYBRID_LAN_DRAIN'
}
$units = $units.TrimStart([char]0xFEFF)
$usings = [regex]::Matches(($units -join "`n"), '(?m)^using [\w.]+;') | ForEach-Object Value | Sort-Object -Unique
$source = ($usings -join "`n") + "`n" + (($units -replace '(?m)^using [\w.]+;', '') -join "`n")
Add-Type -TypeDefinition $source -CompilerOptions $options
$rc = [HybridTransportAndMidRunJoinTests]::Main()
if ($rc -ne 0) { throw "HybridTransportAndMidRunJoinTests returned $rc" }

# Verify source contracts across partial EtgMultiplayerPlugin modules
$checks = 0
function Assert-Pattern([string]$file, [string]$pattern, [string]$message) {
    $script:checks++
    $text = Read-Product $file
    if ($text -notmatch $pattern) { throw "CONTRACT FAILED ($file): $message" }
}

# 1. LifeReasonMidRunWait = 9 preserves deaths=0 during host-directed ghost wait
Assert-Pattern 'EtgMultiplayerLifecycle' 'LifeReasonMidRunWait\s*=\s*9' 'LifeReasonMidRunWait = 9 defined'
Assert-Pattern 'EtgMultiplayerLifecycle' 'life\.reason\s*!=\s*LifeReasonMidRunWait\s*&&\s*life\.deaths\s*<=\s*life\.revivedDeaths' 'HandleCoopLife permits 0-death ghost-wait'
Assert-Pattern 'EtgMultiplayerLifecycle' 'LifeIsDown\(life\.phase\)\s*&&\s*life\.reason\s*!=\s*LifeReasonMidRunWait' 'RecordCoopVitals preserves LifeReasonMidRunWait'
Assert-Pattern 'EtgMultiplayerMidRunJoin' 'EnterMidRunGhostWait' 'EnterMidRunGhostWait present'
Assert-Pattern 'EtgMultiplayerMidRunJoin' 'ReleaseMidRunGhostWait' 'ReleaseMidRunGhostWait present'
Assert-Pattern 'EtgMultiplayerMidRunJoin' 'AnyTeamCombatOrBossRoomActive' 'Team-wide combat detection present'
Assert-Pattern 'EtgMultiplayerMidRunJoin' 'TickClientHotJoinAutoWarp' 'Safe non-combat auto-warp present'

# 2. Floor-1 LobbyLoadBarrier bypass for mid-run joiners
Assert-Pattern 'EtgMultiplayerFloors' '\(floor\.lobbyMembers\s*&\s*\(1\s*<<\s*mySlot\)\)\s*==\s*0' 'ApplyRecoveryFloor bypasses Floor-1 barrier for non-lobby mid-run joiner'
Assert-Pattern 'EtgMultiplayerSession' '\(lobbyLoadMembers\s*&\s*\(1\s*<<\s*mySlot\)\)\s*==\s*0' 'HandleSlotAssign bypasses Floor-1 barrier on UDP reorder'
Assert-Pattern 'EtgMultiplayerFloors' 'clientHotJoinWarpPending\s*=\s*newSession' 'ApplyRecoveryFloor arms hot-join warp only for genuine mid-run joiners'

# 3. Cross-transport recovery & Steam hot-join gating
Assert-Pattern 'EtgMultiplayerReconnect' 'TryMatchCrossTransportClientJournal' 'Cross-transport recovery journal matcher defined'
Assert-Pattern 'EtgMultiplayerIdentity' 'ReleaseSteamParticipant\(identity\)' 'Returning LAN peer releases stale Steam binding'
Assert-Pattern 'EtgMultiplayerSteamDirectory' 'IsExpectedSteamMember[\s\S]*MidRunJoinAllowedInCurrentScene\(\)' 'IsExpectedSteamMember gates Steam hot-join on current scene'
Assert-Pattern 'EtgMultiplayerSteamDirectory' '"etgm_members",\s*OccupiedRunSeats\(\)' 'PublishSteamDiscovery publishes combined LAN+Steam seat count'

# 4. Hybrid lobby state & unified host entry + preserved StartHostSession
Assert-Pattern 'EtgMultiplayerFoyerLobby' 'state\[145\]\s*=\s*lobbySteamOriginMask' 'SendLobbyStateTo packs lobbySteamOriginMask at byte 145'
Assert-Pattern 'EtgMultiplayerFoyerLobby' 'ConnectedLobbySteamOriginMask\(\)\s*&\s*lobbyMembers' 'SendLobbyStateTo masks steam origin bits by lobbyMembers subset'
Assert-Pattern 'EtgMultiplayerLobbyRules' '\(data\[145\]\s*&\s*0xF0\)\s*!=\s*0\s*\|\|\s*\(data\[145\]\s*&\s*~data\[6\]\)\s*!=\s*0' 'ValidateShape permits byte 145 steam origin mask as subset of members'
Assert-Pattern 'EtgMultiplayerMenu' 'SyncUiLanguageState' 'Native UI language state sync helper defined'
Assert-Pattern 'EtgMultiplayerDropInfoText' 'DropInfoTextBuiltinEnglish' 'DropInfo builtin English codex defaults defined'
Assert-Pattern 'EtgMultiplayerTeamEntry' 'PeerTransportOrigin\.Lan' 'TeamRoomEntries populates LAN entries cleanly'
Assert-Pattern 'EtgMultiplayerMenu' 'BeginUnifiedHostSession' 'Unified host session entry defined'
Assert-Pattern 'EtgMultiplayerMenu' 'private void StartHostSession\(string source\)' 'StartHostSession signature preserved for LAN contracts'
Assert-Pattern 'EtgMultiplayerLobbyPanel' 'networkLanSwitchButton' 'Multi-NIC LAN switcher button present on Hybrid lobby board'

# 5. Mid-run joiner gun unlock (Foyer race guard) & direct-to-inventory catch-up weapon grant
Assert-Pattern 'EtgMultiplayerMod' 'FoyerProcessPlayerEnteredPrefix[\s\S]*?!GameManager\.Instance\.IsFoyer\s*\|\|\s*GameManager\.Instance\.IsLoadingLevel' 'FoyerProcessPlayerEnteredPrefix blocks late ProcessPlayerEnteredFoyer after foyer departure'
Assert-Pattern 'EtgMultiplayerMod' 'UnlockDepartedFoyerGuns[\s\S]*?p\.inventory\.ForceNoGun\s*=\s*false' 'UnlockDepartedFoyerGuns clears ForceNoGun'
Assert-Pattern 'EtgMultiplayerFloors' 'CheckClientPlayerReadyForFloorLoad\(' 'TickExplicitFloor checks player inventory readiness before native floor load'
Assert-Pattern 'EtgMultiplayerFloors' 'OnClientFloorNativeReady\(' 'TickExplicitFloor invokes post-load gun unlock hook at FLOOR-NATIVE-READY'
Assert-Pattern 'EtgMultiplayerPickups' 'private bool CommitDirectHostPickup\(' 'CommitDirectHostPickup grants directly via MsgPickupRemove'
Assert-Pattern 'EtgMultiplayerMidRunJoin' 'CommitDirectHostPickup\(gunPrefab' 'GrantMidRunFloorCatchUp grants catch-up guns directly onto joiner'
Assert-Pattern 'EtgMultiplayerMidRunJoin' 'CommitDirectHostPickup\(passivePrefab' 'GrantMidRunFloorCatchUp grants catch-up passives directly onto joiner'
Assert-Pattern 'EtgMultiplayerMidRunJoin' 'CommitDirectHostPickup\(keyPrefab' 'GrantMidRunFloorCatchUp grants catch-up keys directly onto joiner'
Assert-Pattern 'EtgMultiplayerMidRunJoin' 'SelectMidRunGhostWaitAnchor' 'SelectMidRunGhostWaitAnchor chooses safe boss-room corpse/ghost position'
Assert-Pattern 'EtgMultiplayerMidRunJoin' 'Vector2\.Distance\(candidatePos,\s*rewardCenter\)\s*>=\s*5\.0f' 'Boss-room anchor avoids reward pedestal center'
Assert-Pattern 'EtgMultiplayerMidRunJoin' 'bool\s+bossActive\s*=\s*bossRoom\s*&&\s*\(sealedRoom\s*\|\|\s*activeEnemies\)' 'Cleared boss rooms do not block auto-revive'
Assert-Pattern 'EtgMultiplayerMidRunJoin' 'localGhostSpeed\s*=\s*ComputeLocalGhostSpeed\(player\)' 'Ghost-wait initializes localGhostSpeed for movement'
$midRunText = Read-Product 'EtgMultiplayerMidRunJoin'
$script:checks++
if ($midRunText -match 'LootEngine\.SpawnItem|LootEngine\.SpawnCurrency') { throw 'CONTRACT FAILED (EtgMultiplayerMidRunJoin): catch-up rewards must not spawn on ground' }

Write-Host "HYBRID_AND_MIDRUN_CONTRACTS checks=$checks failures=0"
exit 0
