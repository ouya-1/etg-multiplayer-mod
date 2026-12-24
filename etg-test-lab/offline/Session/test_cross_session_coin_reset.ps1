#requires -Version 7
# Offline regression test for cross-session and cross-branch coin terminal ledger resets.
param([string]$SourceRevision, [switch]$IndexOnly)
$ErrorActionPreference = 'Stop'
$project = (Join-Path $PSScriptRoot '../../..')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

$files = @{}
if ($SourceRevision) {
    $paths = git --no-optional-locks -C $project ls-tree -r --name-only $SourceRevision src
    if ($LASTEXITCODE) { throw 'Cannot index baseline' }
    foreach ($path in $paths -like '*.cs') { $files.Add([IO.Path]::GetFileNameWithoutExtension($path),$path) }
} else {
    . (Join-Path $project 'tools/test_input_index.ps1')
    foreach ($item in Get-EtgmSourceFile (Join-Path $project src)) { $files.Add($item.BaseName,$item.FullName) }
}
function Read-Product([string]$name) {
    if (!$files.ContainsKey($name)) { throw "Missing $name" }
    if (-not $SourceRevision) { return [IO.File]::ReadAllText($files[$name]) }
    $lines = & git --no-optional-locks -C $project show "${SourceRevision}:$($files[$name])"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read $name at $SourceRevision" }
    $lines -join "`n"
}

function Coin-Members($file) {
    $inputs = @($file)
    if ($file -eq 'EtgMultiplayerMod') { $inputs += 'EtgMultiplayerModSessionFloorBridge' }
    if ($file -eq 'EtgMultiplayerCoinNamespace' -and $nestedWireAdmission) { $inputs += 'EtgMultiplayerPersonalLootDedup' }
    if ($file -eq 'EtgMultiplayerCoinBaselineTransfer' -and $nestedWireAdmission) { $inputs += 'EtgMultiplayerNpcCoopFixes' }
    if ($file -eq 'EtgMultiplayerCurrency') {
        $inputs += @('CurrencyClaims','CurrencyWorldView','CurrencyAnnounceRuntime','CurrencyBaseline',
            'CurrencyDurability','CurrencyPacketAdapters','CurrencyState','CoinAnnounceRingRules','RecoveryCompletion','ShopStealable','PersonalLootDedup','NpcPersonalRewards','PickupState','CoinAttract') | ForEach-Object { 'EtgMultiplayer'+$_ }
    }
    foreach ($unit in $inputs) {
        if (!$files.ContainsKey($unit)) { continue }
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product $unit))
        $tree.GetRoot().Members.Members | Where-Object {
            $_.Identifier.ValueText -cin 'EtgMultiplayerPlugin','EtgMultiplayerCurrencyState','CoinAnnounceRingRules'
        }
    }
}
$guard = if ($files.ContainsKey('EtgMultiplayerSharedPickupSpawnScopeCore')) {
    & (Join-Path $PSScriptRoot '../World/test_v8_r1_shared_pickup_spawn_scope.ps1') -ProjectionOnly -Pickups (Read-Product EtgMultiplayerPickups) -Core (Read-Product EtgMultiplayerSharedPickupSpawnScopeCore)
} else {
    (Read-Product EtgMultiplayerPickups) -split '\r?\n' -cmatch 'private bool spawningSharedPickup;'
}
$gate = if ($files.ContainsKey('EtgMultiplayerIncomeBaselineGateCore')) {
    & (Join-Path $PSScriptRoot '../Gameplay/test_v8_r2_income_baseline_gate.ps1') -ProjectionOnly -Core (Read-Product EtgMultiplayerIncomeBaselineGateCore)
} elseif ($SourceRevision) {
    # Pre-gate control: use the pinned fields and its own initializers.
    foreach ($flag in 'incomeBaselineInstalled','liveCoinsInstalled','incomeWalletRestored') {
        $found = @((Coin-Members EtgMultiplayerCurrency).Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains $flag })
        if ($found.Count -ne 1) { throw "Missing historical flag: $flag" }
        $found[0].ToString()
    }
    'void SetWalletRestored(bool value) { incomeWalletRestored = value; }'
} else { throw 'Missing income baseline gate' }
# Share the resolved product manifest with #710 (no regex parsing of this script).
$members = [ordered]@{
    EtgMultiplayerFloors = @('FloorDescriptor','ApplyRecoveryFloor')
    EtgMultiplayerMod = @('ResetLocalSessionState','BeginRecoveryBarrier','TickRecoveryBarrier','RecoveryNamespaceMatches','RecoveryBaselineReady')
    EtgMultiplayerCurrency = @(
        'ResetIncomeState','WorldCoinReset','IncomeApplicationReady','IncomeDomainProvider','IncomeDomainReady','OnIncomeRecoveryCancelled',
        'HandleCoinBaseline','ValidateLiveCoinBaselineRows','InstallIncomeBaseline','TryPrepareBaselineCoinState','InstallBaselineCoinState',
        'ApplyLiveCoinBaseline','BuildCoinBaseline','baselineIdFrom','SyntheticCommit','CommitContentHash','TryCompleteAllAdoptedCoins','TryCompleteAdoptedCoinsForId','TryCompleteAdoptedCoin','RecomputeMinUnadoptedCoinToken','IsCoinTokenBefore','coinAnnounceDeadKeys','CoinTokenRingMod','CoinTokenRingHalf',
        'CoinWirePose','FollowCoinWirePose','CreateCoinReplica','DestroyCoinReplica','RetireCoinView','StartCoinFlight',
        'HandleCoinGrant','HandleCoinSpawn','BuildCoinGrant','ApplyIncomeCommit','HoldCoinGrant','WalletAckState','RequestIncomeBaseline',
        'WorldCoin','CoinFlight','AnnouncedCoin','RejectedCoinRef','AnnounceReceipt','AnnounceWindow','PendingIncomeCommit','CoinRemoveResend',
        'incomeWallets','worldCoins','coinIdByObject','coinFlights','clientClaims','announcedCoins','pendingAnnounceSendQueue','minUnadoptedCoinToken',
        'coinAnnounceRetryCursor','coinAnnounceLastWakeAt','rejectedCoinObjects','rejectedCoinRefs',
        'announceWindows','pendingCoinExpirations','coinClaims','pendingIncomeCommits','coinRemoveResends',
        'localCollectedMetaCoins','metaCoinClaimsSent','coinSpawnResendAfter',
        'MsgCoinBaseline','MsgCoinGrant','MsgCoinSpawn','CoinGrantPacketSize','CoinSpawnPacketSize','CoinBaselineCoinSize','CoinPhaseGrounded',
        'CoinBaselineRequestSeconds','CoinWirePoseDeadZone','CoinWirePoseDeadZoneSq','AckNeedBaseline'
    )
    EtgMultiplayerCoinNamespace = @('coinNamespace','installingCoinNamespace','replacingCoinNamespace','StampCoinPacket','UnpackCoinPacket','AcceptCoinPacket')
    EtgMultiplayerCoinBaselineTransfer = @('CoinBaselineDelivery','coinBaselineDeliveries','coinBaselineReceiver','coinBaselineSequence','ResetCoinBaselineTransfers','coinSnapshotApplying','coinSnapshotRevisionBoundary')
}

# The builders moved out of Currency.cs. Use the selected revision throughout.
$projectionUnits = @()
if ($files.ContainsKey('EtgMultiplayerCurrencyPacketAdapters')) {
    $selected = Read-Product EtgMultiplayerCurrencyPacketAdapters
    if ($selected.Contains('internal static class CoinPacketBodyCodec')) {
        $members.EtgMultiplayerCurrency += 'CoinNativeWords'
        $projectionUnits += $selected
    }
}
$defines = @()
$nestedWireAdmission = $files.ContainsKey('EtgMultiplayerWireSessionAdmissionIdentityCore') -and
    (Read-Product EtgMultiplayerWireSessionAdmissionIdentityCore).Contains('internal sealed class State')
if ((Read-Product 'EtgMultiplayerCurrency').Contains('new StatsBytes') -or
    ($files.ContainsKey('EtgMultiplayerCurrencyBaseline') -and (Read-Product EtgMultiplayerCurrencyBaseline).Contains('new StatsBytes'))) {
    $members['EtgMultiplayerCombat'] = @('StatsBytes')
}

if ($files.ContainsKey('EtgMultiplayerCoinAnnounceRingRules')) {
    $projectionUnits += Read-Product EtgMultiplayerCoinAnnounceRingRules
}
$currentCoinFlow = !$IndexOnly -and $files.ContainsKey('EtgMultiplayerCurrencyBaseline') -and
    (Read-Product EtgMultiplayerCurrencyBaseline).Contains('internal static class CurrencyBaselineFlow')
$externalCoinNamespace = (Read-Product EtgMultiplayerCoinNamespace) -match '(?m)^    internal sealed class CoinNamespaceInstallCore\b'
if ($externalCoinNamespace) {
    $projectionUnits += Read-Product EtgMultiplayerCoinNamespace
} elseif ((Read-Product EtgMultiplayerCoinNamespace).Contains('CoinNamespaceWrite64')) {
    $members.EtgMultiplayerCoinNamespace += 'CoinNamespaceBytes','CoinNamespaceWrite64'
}
if ($files.ContainsKey('EtgMultiplayerSessionAuthorityCore')) {
    $defines += '#define COIN_AUTHORITY'
    $projectionUnits += Read-Product EtgMultiplayerSessionAuthorityCore
    if (!$nestedWireAdmission) { $projectionUnits += Read-Product EtgMultiplayerSessionAuthorityAccess }
}
if ($files.ContainsKey('EtgMultiplayerConnectionStateCore')) {
    $defines += '#define COIN_CONNECTION'
    $projectionUnits += Read-Product EtgMultiplayerConnectionStateCore
    $members['EtgMultiplayerModNetworkHeartbeat'] = @('connectionState','link','sinceLastRx')
}
if ($files.ContainsKey('EtgMultiplayerClientRecoveryGateCore')) {
    $defines += '#define COIN_RECOVERY'
    $projectionUnits += Read-Product EtgMultiplayerClientRecoveryGateCore
    $members['EtgMultiplayerReconnect'] = @('ResetClientRecoveryForEpoch')
}
if ($files.ContainsKey('EtgMultiplayerCompatCustomFloor')) {
    $projectionUnits += Read-Product EtgMultiplayerCompatCustomFloor
}
$floors = Read-Product EtgMultiplayerFloors
$splitCheckpoint = $files.ContainsKey('EtgMultiplayerDifficultyScaling') -and
    (Read-Product EtgMultiplayerDifficultyScaling).Contains('HostCheckpointCodecAndState checkpointCodecAndState')
if ($floors.Contains('pendingDifficultyPacket')) {
    $defines += '#define COIN_DIFFICULTY'
    if ($splitCheckpoint) {
        $members['EtgMultiplayerDifficultyScaling'] = @('checkpointCodecAndState','runFloorDifficulty','ClearPendingFloorDifficulty','ApplyAuthoritativeFloorDifficulty')
    } else {
    $members['EtgMultiplayerDifficultyRun'] = @('lockedRunDifficultyRules','activeFloorDifficultyRules',
        'pendingFloorDifficultyRules','pendingFloorDiffEpoch','hasPendingFloorDifficulty','lockedFloorDiffEpoch',
        'hasLockedFloorDifficulty','ClearPendingFloorDifficulty','ApplyAuthoritativeFloorDifficulty')
    }
}
if ($floors.Contains('GameplayRunId()')) {
    $members.EtgMultiplayerFloors += 'GameplayRunId'
    if ($floors.Contains('WriteFloorsWire')) {
        $members.EtgMultiplayerFloors += 'FloorsWireBits','WriteFloorsWire','CopyFloorsWire'
    }
}
# Current and historical fixtures must use storage from their own source revision.
$phase2 = $files.ContainsKey('EtgMultiplayerCoinIncomeProgressCore')
function Coin-Core([string]$file,[string]$type,[string[]]$names) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product ('EtgMultiplayer'+$file))).GetRoot()
    $types = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type })
    if ($types.Count -ne 1) { throw "Missing unique $type in $file" }
    if (!$names) { return $types[0].ToString() }
    $body = foreach ($name in $names) {
        $hits = @($types[0].Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($hits.Count -ne 1) { throw "Missing unique $type.$name" }
        $hits[0].ToString()
    }
    'private sealed class ' + $type + ' {' + ($body -join [Environment]::NewLine) + '}'
}
if ($phase2) {
    $members.EtgMultiplayerCurrency = @($members.EtgMultiplayerCurrency | Where-Object {
        $_ -cnotin 'minUnadoptedCoinToken','coinAnnounceRetryCursor','coinAnnounceLastWakeAt','coinSpawnResendAfter'
    }) + 'coinIncomeProgress','coinAnnounceCursor','coinRegistration','incomeBaselinePersistence','HostRecentTeamMintCapacity'
    $members.EtgMultiplayerCoinNamespace = @($members.EtgMultiplayerCoinNamespace | Where-Object {
        $_ -cnotin 'coinNamespace','installingCoinNamespace','replacingCoinNamespace'
    }) + 'coinNamespaceInstall'
    if (!$externalCoinNamespace) { $members.EtgMultiplayerCoinNamespace += 'CoinNamespaceInstallCore' }
    $members.EtgMultiplayerCoinBaselineTransfer = @($members.EtgMultiplayerCoinBaselineTransfer | Where-Object {
        $_ -cne 'coinBaselineSequence' }) + 'ApplyPendingCoinSnapshot'
    # In older revisions the holder came with the nested core's full source.
    if (!$SourceRevision -or (Coin-Members EtgMultiplayerCoinBaselineTransfer).Members.Declaration.Variables.Identifier.ValueText -ccontains 'coinBaselineSnapshots') {
        $members.EtgMultiplayerCoinBaselineTransfer += 'coinBaselineSnapshots','MatchesCoinBaselineSnapshot'
    }
    $members.EtgMultiplayerFloors += 'FloorWindowState','floorArrival'
    $members.EtgMultiplayerMod += 'sessionFloorFollow','hostSeed','sessionSeedCache','followLoadTimer','lastFollowedFloor','pendingStartSeen'
    if ($splitCheckpoint) {
        $checkpoint = (Coin-Core HostCheckpointState HostCheckpointCodecAndState @('runFloorDifficulty','RunFloorDifficulty',
            'ClearPendingFloor','ApplyAuthoritativeFloor')) -creplace '^private ', 'internal '
        $projectionUnits += 'namespace EtgMultiplayer { using FloorDescriptor = EtgMultiplayerPlugin.FloorDescriptor; ' + $checkpoint + '}'
    } else { $members.EtgMultiplayerDifficultyRun += 'runFloorDifficulty' }
    $externalWarp = (Read-Product EtgMultiplayerMidRunJoin) -match '(?m)^    internal sealed class MidRunJoinFlow\b'
    if ($externalWarp) {
        $members['EtgMultiplayerGhostEquipment'] = @('midRunGhostWait','MidRunJoin','midRunJoinWarpIntent')
        $projectionUnits += 'namespace EtgMultiplayer {' +
            ((Coin-Core MidRunJoin MidRunJoinFlow @('midRunJoinWarpIntent','WarpIntent')) -creplace '^private ', 'internal ') +
            'public partial class EtgMultiplayerPlugin {' + (Coin-Core GhostEquipment MidRunGhostWaitFlagCore @('Flow')) + '}}'
    } else { $members['EtgMultiplayerMidRunJoin'] = @('midRunJoinWarpIntent') }
    $members['EtgMultiplayerCoinAttract'] = @('CoinAttractSnapshotFrameCore','coinAttractSnapshot')
    $members['EtgMultiplayerFoyerLobby'] = @('lobbyRuleSnapshot')
    if ($nestedWireAdmission) {
        # Current selected revision owns the admission and the real getter in AuthorityAccess.
        $members['EtgMultiplayerSessionAuthorityAccess'] = @('sessionAuthority','sessionStarted','hosting','hostFloorCounter','mySlot','myFloor','sessionEpoch',
            'wireAdmission','wireSessionId','runIdentityHello','runId')
        $projectionUnits += Read-Product EtgMultiplayerWireSessionAdmissionIdentityCore
    } else { $members['EtgMultiplayerIdentity'] = @('wireAdmission','runIdentityHello','runId') }
    $members['EtgMultiplayerBlanks'] = @('gameplayRunBranchIdentity')
    $externalProgress = (Read-Product EtgMultiplayerClientRecoveryProgressCore) -match '(?m)^    internal sealed class ClientRecoveryProgressCore\b'
    if ($externalProgress) {
        if ($currentCoinFlow) {
            # ResetClientRecoveryForEpoch uses Retire, not the native protection or persistence paths.
            $retire = (Coin-Core ClientRecoveryProgressCore ClientRecoveryProgressCore @('clientRecoveryApplied','clientRecoveryCompletedEpoch','Applied','CompletedEpoch','Retire')) -creplace '^private ', 'internal '
            $projectionUnits += 'namespace EtgMultiplayer {' + $retire + '}'
        } else { $projectionUnits += Read-Product EtgMultiplayerClientRecoveryProgressCore }
    }
    $progressHost = if ($externalProgress) { 'EtgMultiplayerRecoveryState' } else { 'EtgMultiplayerClientRecoveryProgressCore' }
    $members[$progressHost] = @('clientRecoveryProgress','clientRecoveryApplied','clientRecoveryCompletedEpoch')
    foreach ($part in 'CoinIncomeProgressCore','CoinAnnounceCursorCore','CoinRegistrationCore','IncomeBaselinePersistenceCore',
        'CoinBaselineSnapshotStateCore','SessionFloorFollowStateCore','RunIdentityHelloStateCore','CoopRecoveryInteractionCore',
        'MidRunJoinWarpIntentCore','FloorArrivalHandoffCore','LobbyRules') {
        $projectionUnits += Read-Product ('EtgMultiplayer' + $part)
    }
    $projectionUnits += 'namespace EtgMultiplayer {' + (Coin-Core FoyerLobby LobbyRuleSnapshotCore) +
        (Coin-Core DifficultyRun RunFloorDifficultySelectionCore) + '}'
    $coreSlices = @(
        if (!$nestedWireAdmission) { Coin-Core WireSessionAdmissionIdentityCore WireSessionAdmissionIdentityCore @('wireSessionId','WireSessionId','BeginHost','Leave') }
        Coin-Core Blanks GameplayRunBranchIdentityCore @('runBranchId','Snapshot','Clear')
        if (!$externalProgress) { Coin-Core ClientRecoveryProgressCore ClientRecoveryProgressCore @('clientRecoveryApplied','clientRecoveryCompletedEpoch','Applied','CompletedEpoch','Retire') }
    )
    $projectionUnits += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($coreSlices -join [Environment]::NewLine) + '}}'
}
if ($externalCoinNamespace) { $members.EtgMultiplayerCoinNamespace += 'CoinNamespacePort' }
if ($IndexOnly) { $members.Remove('EtgMultiplayerCoinBaselineTransfer') }
$adoptions = @('TryCompleteAllAdoptedCoins','TryCompleteAdoptedCoinsForId','TryCompleteAdoptedCoin','RecomputeMinUnadoptedCoinToken')
$announceFlow = if ($files.ContainsKey('EtgMultiplayerCurrencyAnnounceRuntime')) {
    $announceTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product EtgMultiplayerCurrencyAnnounceRuntime))
    @($announceTree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'CurrencyAnnounceCoordinator' })
}
$extracted = foreach ($file in $members.Keys) {
    $plugin = @(Coin-Members $file)
    foreach ($name in $members[$file]) {
        $node = @($plugin.Members | Where-Object {
            if ($_.Declaration) { return $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
            $_.Identifier.ValueText -ceq $name
        })
        if ($name -eq 'WriteFloorsWire') {
            $node = @($node | Where-Object { $_.ParameterList.Parameters[2].Type.ToString() -ceq 'uint' })
        }
        if (!$IndexOnly -and $name -eq 'rejectedCoinObjects' -and $node.Count -eq 0) { continue }
        if ($node.Count -ne 1) { throw "Expected one $file.$name, found $($node.Count)" }
        $text = $node[0].ToString()
        if ($name -ceq 'ApplyRecoveryFloor' -and $text.Contains('domainRoutes.Cleanup(')) {
            . (Join-Path $PSScriptRoot 'session_authority_projection.ps1')
            $text = Expand-SessionCleanup $text (Read-Product EtgMultiplayerSession)
        }
        if ($currentCoinFlow -and $node[0].Parent.Identifier.ValueText -ceq 'EtgMultiplayerCurrencyState' -and $node[0].Declaration) {
            # Legacy harness names must address the same per-instance storage as the production ports.
            $text = 'private ' + $node[0].Declaration.Type + ' ' + $name + ' { get { return currencyState.' + $name + '; } }'
        }
        if ($file -eq 'EtgMultiplayerCurrency' -and $name -cin $adoptions -and $text.Contains("CurrencyAnnounceCoordinator.$name(new CurrencyAnnouncePort(this)")) {
            $method = @($announceFlow.Members | Where-Object { $_.Identifier.ValueText -ceq $name -and $_.ParameterList.Parameters[0].Type.ToString() -ceq 'Port' })
            if ($method.Count -ne 1) { throw "Missing unique production CurrencyAnnounceCoordinator.$name" }
            # The inherited fixture flattens CurrencyState only. Keep the real method's
            # algorithm, collection writes and terminal checks, removing the typed adapter seam.
            $text = $method[0].ToString() -creplace '^internal static ', 'private '
            $text = $text.Replace('(Port port, ', '(').Replace('(Port port)', '()').
                Replace('port.currencyState.', 'currencyState.').Replace('port.myFloor','myFloor').
                Replace('port.ResetCoinPickupLatch(', 'ResetCoinPickupLatch(').Replace('TryCompleteAdoptedCoin(port, ', 'TryCompleteAdoptedCoin(')
            if ($text -cmatch '\bport\b') { throw "Unbound production currency port in $name" }
        }
        $text
    }
}

# #710 can consume the same adapted fixture text after dot-sourcing -IndexOnly.
$coinFixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CrossSessionCoinResetTests.cs'))
if ($phase2) {
    $edits = [ordered]@{
        'private Guid wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid(), runBranchId = Guid.Empty;' = @'
private Guid wireSessionId { get { return wireAdmission.WireSessionId; } set { wireAdmission.BeginHost(value); } }
        // Seed explicit historical branch identities in the fixture only. All runtime reads and clears use real core storage.
        private Guid runBranchId {
            get { return gameplayRunBranchIdentity.Snapshot; }
            set { typeof(GameplayRunBranchIdentityCore).GetField("runBranchId", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(gameplayRunBranchIdentity, value); }
        }
        private ulong coinNamespace {
            get { return coinNamespaceInstall.Active; }
            set {
                coinNamespaceInstall.BeginClientInstall(value);
                coinNamespaceInstall.ApplyPreparedClientNamespace(true);
                coinNamespaceInstall.EndCoinStateInstall();
                coinNamespaceInstall.EndClientInstall();
            }
        }
        public EtgMultiplayerPlugin() {
            wireAdmission.BeginHost(Guid.NewGuid());
            sessionFloorFollow.AdoptHostSeed(111);
            sessionFloorFollow.AcceptFloorSeed(111);
            sessionFloorFollow.RecordFollowedFloor(1);
            runIdentityHello.BindGameplayRun(this);
        }
'@
        'private Guid participantId = Guid.NewGuid(), incomeBranchAuthority = Guid.Empty;' = 'private Guid participantId = Guid.NewGuid(); private Guid incomeBranchAuthority { get { return incomeBaselinePersistence.BranchAuthority; } }'
        'private Guid incomeBaselineId;' = 'private Guid incomeBaselineId { get { return incomeBaselinePersistence.BaselineId; } }'
        'private int hostSeed = 111, sessionSeedCache = 111, lastFollowedFloor = 1;' = ''
        'private float followLoadTimer = -1f, startLoadTimer = -1f, floorReadySendTimer;' = 'private float floorReadySendTimer;'
        'private int lobbyLoadMembers;' = 'private int lobbyLoadMembers { get { return floorArrival.LobbyMembers; } }'
        'private bool clientHostResumeRequired, clientRecoveryApplied, pendingStartSeen;' = 'private bool clientHostResumeRequired { get { return coopRecoveryInteraction.HostResumeRequired; } }'
        'private uint clientRecoveryCompletedEpoch, clientHostResumeCompletedEpoch;' = 'private uint clientHostResumeCompletedEpoch;'
        'clientHostResumeRequired = false; clientHostResumeCompletedEpoch = 0;' = 'coopRecoveryInteraction.ClearHostResumeRequirement(); clientHostResumeCompletedEpoch = 0;'
        'incomeBaselineInstalls, coinTerminalCapacityHolds, liveBaselineCoins,' = 'incomeBaselineInstalls, liveBaselineCoins,'
        'private int acknowledgements, needBaselineRequests;' = 'private long coinTerminalCapacityHolds { get { return coinIncomeProgress.CoinTerminalCapacityHolds; } } private int acknowledgements, needBaselineRequests;'
        'client.lastFollowedFloor = 1;' = 'client.sessionFloorFollow.RecordFollowedFloor(1);'
        'client.followLoadTimer = -1f;' = 'client.sessionFloorFollow.CloseFollowWindow();'
        'client.pendingStartSeen = false;' = 'client.sessionFloorFollow.ConsumeStart();'
        'resumed.lastFollowedFloor = 2;' = 'resumed.sessionFloorFollow.RecordFollowedFloor(2);'
        'resumed.followLoadTimer = -1f;' = 'resumed.sessionFloorFollow.CloseFollowWindow();'
        'resumed.pendingStartSeen = false;' = 'resumed.sessionFloorFollow.ConsumeStart();'
    }
    if ($nestedWireAdmission) {
        # Use the production getter; fixture staging below still seeds via State.BeginHost.
        $wireDeclaration = 'private Guid wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid(), runBranchId = Guid.Empty;'
        $oldAlias = 'private Guid wireSessionId { get { return wireAdmission.WireSessionId; } set { wireAdmission.BeginHost(value); } }'
        $edits[$wireDeclaration] = $edits[$wireDeclaration].Replace($oldAlias, '')
    }
    foreach ($from in $edits.Keys) {
        if ([regex]::Matches($coinFixture,[regex]::Escape($from)).Count -ne 1) { throw "Ambiguous or missing fixture setup: $from" }
        $coinFixture = $coinFixture.Replace($from,$edits[$from])
    }
}
if ($IndexOnly) { return }
$units = @('EtgMultiplayerCoinBaselineWire','EtgMultiplayerIncome','EtgMultiplayerRecoveryReadiness',
    'EtgMultiplayerProtocol','EtgMultiplayerReliableStream','EtgMultiplayerMetaCoinRules','EtgMultiplayerPersonalCoinRules','EtgMultiplayerTransport') |
    ForEach-Object { Read-Product $_ }
if ($files.ContainsKey('EtgMultiplayerDifficultyRules')) { $units += Read-Product EtgMultiplayerDifficultyRules; $units += Read-Product EtgMultiplayerDifficultyWire }
if ($units[0].Contains('PacketSlice')) { $units += Read-Product 'EtgMultiplayerPacketSlice' }
$units += $projectionUnits
if (!$SourceRevision) { $units += Read-Product CoinWire }
if ($currentCoinFlow) {
    function Product([string]$name) { Read-Product ('EtgMultiplayer' + $name) }
    $fixture = $coinFixture.Replace('private sealed class Peer {', 'internal sealed class Peer { internal uint originBinding = 10;').
        Replace('private Dungeonator.RoomHandler CoinAttractRoomAt(Vector2 point)', 'private static Dungeonator.RoomHandler CoinAttractRoomAt(Vector2 point)').
        Replace('client.coinTerminalStaleRejects', 'client.currencyState.coinTerminalStaleRejects')
    # Direct legacy observations and setup use the same real baseline gate as the product.
    $gate = @'
private bool incomeBaselineInstalled { get { return currencyState.incomeBaselineInstalled; } }
private bool liveCoinsInstalled { get { return currencyState.liveCoinsInstalled; } }
private bool incomeWalletRestored { get { return currencyState.incomeWalletRestored; } }
private void SetWalletRestored(bool value) { currencyState.SetWalletRestored(value); }
'@
    function Coin-MembersOf([string]$File, [string]$Type, [string[]]$Names) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Product $File)).GetRoot()
        $nodes = @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Type })
        if ($nodes.Count -ne 1) { throw "Expected one $Type in $File" }
        foreach ($name in $Names) {
            $selected = @($nodes[0].Members | Where-Object {
                $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
            if ($selected.Count -ne 1) { throw "Expected one $Type.$name in $File" }
            $selected[0].ToString()
        }
    }
    # No parallel ledgers: the older fixture's unqualified reads forward to the
    # same actual state that the transport and the baseline port will mutate.
    $currencyField = (Coin-MembersOf Currency EtgMultiplayerPlugin @('currencyState'))
    $fixture = $fixture.Replace('private EtgMultiplayerPlugin currencyState { get { return this; } }', $currencyField).
        Replace('private readonly IncomeLedger incomeLedger = new IncomeLedger();','private IncomeLedger incomeLedger { get { return currencyState.incomeLedger; } }').
        Replace('private readonly CoinTerminalLedger coinTerminals = new CoinTerminalLedger();','private CoinTerminalLedger coinTerminals { get { return currencyState.coinTerminals; } }')
    $baselinePort = Coin-MembersOf ShopStealable EtgMultiplayerPlugin @('CurrencyBaselinePort')
    $recoveryFields = Coin-MembersOf RecoveryCompletion EtgMultiplayerPlugin @('clientRecoveryGate','clientRecoveryRequired','pendingClientJournal','coopRecoveryInteraction')
    # Project the real state and its record types, not the unrelated file-writer
    # handle. The fixture's existing persistence seam stays detached from disk.
    $stateSource = Product CurrencyState
    $stateRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($stateSource).GetRoot()
    $stateType = @($stateRoot.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerCurrencyState' })
    if ($stateType.Count -ne 1) { throw 'Expected one real currency state owner' }
    $fileWrite = @($stateType[0].Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'incomeRecoveryWrite' })
    if ($fileWrite.Count -ne 1 -or $fileWrite[0].Declaration.Type.ToString() -cne 'RecoveryFileWriter.Write') { throw 'Unexpected income file-write handle' }
    $units += $stateSource.Remove($fileWrite[0].SpanStart,$fileWrite[0].Span.Length)
    $records = Coin-MembersOf Currency EtgMultiplayerPlugin @('MetaClaimResend','HostRecentTeamMint','PendingPersonalCoinCredit')
    $units += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($records -join [char]10) + '}}'
    $fixture = $fixture.Replace('private static void LogBoth(string message) { }','private void LogBoth(string message) { }')
    $units += Product CurrencyBaseline
    $units += Product IncomeBaselineGateCore
    $units += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + (@($baselinePort) + $recoveryFields -join [char]10) + '}}'
    # The durability helper here is only the existing packet identity/serialization
    # math, never its file writer, ACK completion or enqueue path.
    $commitMath = Coin-MembersOf CurrencyDurability IncomeJournalDurability @('CommitContentHash','SyntheticCommit')
    $units += 'namespace EtgMultiplayer { internal static class IncomeJournalDurability {' + ($commitMath -join [char]10) + '}}'
    $words = Coin-MembersOf RecoveryCompletion EtgMultiplayerPlugin @('PutIncomeWord32','PutIncomeWord64')
    $wireConstants = Coin-MembersOf Currency EtgMultiplayerPlugin @('CoinPhaseExpired','CoinGrantAckPacketSize','MsgCoinGrantAck')
    $claims = @(Coin-MembersOf CurrencyClaims CurrencyClaimCoordinator @('ApplyIncomeCommit','HoldCoinGrant','HandleCoinGrant','WalletAckState','SendIncomeAck'))
    $view = @(Coin-MembersOf CurrencyWorldView WorldCoinPresentation @('HandleCoinSpawn','FollowCoinWirePose','CreateCoinReplica','DestroyCoinReplica',
        'StartCoinFlight','RetireCoinView'))
    # Narrow each real struct to the members directly referenced by the selected
    # flow, preserving its constructor and the production receiver.
    function Coin-Port([string]$File,[string]$Type,[string[]]$Bodies) {
        $text = $Bodies -join [char]10
        $methods = @([regex]::Matches($text,'\b(?:port|Port)\.(?<member>\w+)') | ForEach-Object {$_.Groups['member'].Value} | Sort-Object -CaseSensitive -Unique)
        "internal struct $Type {" + ((Coin-MembersOf $File $Type (@('owner',$Type) + $methods)) -join [char]10) + '}'
    }
    function Coin-Flow([string]$File,[string]$Type,[string]$Declaration,[string[]]$Bodies) {
        # Lexical aliases are per unit, not part of the common imports.
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Product $File)).GetRoot()
        $typeNode = @($root.Members.Members | Where-Object {$_.Identifier.ValueText -ceq $Type})
        if ($typeNode.Count -ne 1) { throw "Expected one namespace-level $Type" }
        $unitAliases = @($root.Usings | Where-Object Alias | ForEach-Object ToString)
        $localAliases = @($typeNode[0].Parent.Usings | Where-Object Alias | ForEach-Object ToString)
        ($unitAliases -join [char]10) + [char]10 + 'namespace EtgMultiplayer {' + ($localAliases -join [char]10) + [char]10 + $Declaration + ' {' + ($Bodies -join [char]10) + '}}'
    }
    $units += Coin-Flow CurrencyClaims CurrencyClaimCoordinator 'internal sealed class CurrencyClaimCoordinator' $claims
    $units += Coin-Flow CurrencyWorldView WorldCoinPresentation 'internal static class WorldCoinPresentation' $view
    $claimPort = Coin-Port CoinAttract CurrencyClaimPort $claims
    $viewPort = Coin-Port PickupState WorldCoinViewPort $view
    $claimState = 'private sealed class CoinAttractLocalState {' + (Coin-MembersOf CoinAttract CoinAttractLocalState @('Claims')) + '}'
    $claimOwner = Coin-MembersOf CoinAttract EtgMultiplayerPlugin @('coinAttractLocalState','CurrencyClaims')
    $extra = @($words) + $wireConstants + @($claimPort,$viewPort,$claimState) + $claimOwner + @('private void SendRunPacket(byte[] packet, PeerHandle target) { TrySendTo(packet, target); }')
    $units += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($extra -join [char]10) + '}}'
    $units += $fixture
    $units += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + (@($guard) + @($gate) + $extracted -join [Environment]::NewLine) + '}}'
    # Keep lexical aliases in their original units and compile exclusively to memory.
    $units = $units.TrimStart([char]0xFEFF)
    $usings = [regex]::Matches(($units -join [char]10), '(?m)^using [\w.]+;') | ForEach-Object Value | Where-Object { $_ -cne 'using BepInEx;' } | Sort-Object -Unique
    $imports = ($usings -join [char]10) + [char]10
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5).WithPreprocessorSymbols([string[]]@($defines -replace '^#define ', ''))
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($unit in $units) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($imports + ($unit -replace '(?m)^using [\w.]+;', ''), $options)
    })
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($path in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)
    })
    $program = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('CrossSessionCoinReset', $trees, $refs,
        [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary))
    $image = [IO.MemoryStream]::new()
    try {
        $result = $program.Emit($image)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error | Select-Object -First 24) -join [Environment]::NewLine) }
        $assembly = [Reflection.Assembly]::Load($image.ToArray())
    } finally { $image.Dispose() }
    exit $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)::Main()
}
$units += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + (@($guard) + @($gate) + $extracted -join "`n") + '}}'
$units += $coinFixture
$units = $units.TrimStart([char]0xFEFF)
$usings = [regex]::Matches(($units -join "`n"), '(?m)^using [\w.]+;') | ForEach-Object Value | Sort-Object -Unique
$source = (($defines + $usings) -join "`n") + "`n" + (($units -replace '(?m)^using [\w.]+;', '') -join "`n")
Add-Type -TypeDefinition $source -CompilerOptions @('/langversion:5','/nowarn:0649,0414,0169,0108')
exit [EtgMultiplayer.EtgMultiplayerPlugin]::Main()
