#requires -Version 7
# Offline regression test for cross-session and cross-branch coin terminal ledger resets.
param([string]$SourceRevision, [switch]$IndexOnly)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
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
    if ($file -eq 'EtgMultiplayerCurrency') {
        $inputs += @('CurrencyClaims','CurrencyWorldView','CurrencyAnnounceRuntime','CurrencyBaseline',
            'CurrencyDurability','CurrencyPacketAdapters','CurrencyState','CoinAnnounceRingRules') | ForEach-Object { 'EtgMultiplayer'+$_ }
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
    & (Join-Path $PSScriptRoot 'test_v8_r1_shared_pickup_spawn_scope.ps1') -ProjectionOnly -Pickups (Read-Product EtgMultiplayerPickups) -Core (Read-Product EtgMultiplayerSharedPickupSpawnScopeCore)
} else {
    (Read-Product EtgMultiplayerPickups) -split '\r?\n' -cmatch 'private bool spawningSharedPickup;'
}
$gate = if ($files.ContainsKey('EtgMultiplayerIncomeBaselineGateCore')) {
    & (Join-Path $PSScriptRoot 'test_v8_r2_income_baseline_gate.ps1') -ProjectionOnly -Core (Read-Product EtgMultiplayerIncomeBaselineGateCore)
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
$defines = @()
if ((Read-Product 'EtgMultiplayerCurrency').Contains('new StatsBytes') -or
    ($files.ContainsKey('EtgMultiplayerCurrencyBaseline') -and (Read-Product EtgMultiplayerCurrencyBaseline).Contains('new StatsBytes'))) {
    $members['EtgMultiplayerCombat'] = @('StatsBytes')
}

if ($files.ContainsKey('EtgMultiplayerCoinAnnounceRingRules')) {
    $projectionUnits += Read-Product EtgMultiplayerCoinAnnounceRingRules
}
if ((Read-Product EtgMultiplayerCoinNamespace).Contains('CoinNamespaceWrite64')) {
    $members.EtgMultiplayerCoinNamespace += 'CoinNamespaceBytes','CoinNamespaceWrite64'
}
if ($files.ContainsKey('EtgMultiplayerSessionAuthorityCore')) {
    $defines += '#define COIN_AUTHORITY'
    $projectionUnits += Read-Product EtgMultiplayerSessionAuthorityCore
    $projectionUnits += Read-Product EtgMultiplayerSessionAuthorityAccess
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
if ($floors.Contains('pendingDifficultyPacket')) {
    $defines += '#define COIN_DIFFICULTY'
    $members['EtgMultiplayerDifficultyRun'] = @('lockedRunDifficultyRules','activeFloorDifficultyRules',
        'pendingFloorDifficultyRules','pendingFloorDiffEpoch','hasPendingFloorDifficulty','lockedFloorDiffEpoch',
        'hasLockedFloorDifficulty','ClearPendingFloorDifficulty','ApplyAuthoritativeFloorDifficulty')
}
if ($floors.Contains('GameplayRunId()')) {
    $members.EtgMultiplayerFloors += 'GameplayRunId'
    if ($floors.Contains('WriteFloorsWire')) {
        $members.EtgMultiplayerFloors += 'FloorsWireBits','WriteFloorsWire','CopyFloorsWire'
    }
}
if ($IndexOnly) { $members.Remove('EtgMultiplayerCoinBaselineTransfer') }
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
        $node[0].ToString()
    }
}

if ($IndexOnly) { return }
$units = @('EtgMultiplayerCoinBaselineWire','EtgMultiplayerIncome','EtgMultiplayerRecoveryReadiness',
    'EtgMultiplayerProtocol','EtgMultiplayerReliableStream','EtgMultiplayerMetaCoinRules','EtgMultiplayerPersonalCoinRules','EtgMultiplayerTransport') |
    ForEach-Object { Read-Product $_ }
if ($files.ContainsKey('EtgMultiplayerDifficultyRules')) { $units += Read-Product EtgMultiplayerDifficultyRules; $units += Read-Product EtgMultiplayerDifficultyWire }
if ($units[0].Contains('PacketSlice')) { $units += Read-Product 'EtgMultiplayerPacketSlice' }
$units += $projectionUnits
$units += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + (@($guard) + @($gate) + $extracted -join "`n") + '}}'
$units += [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CrossSessionCoinResetTests.cs'))
$units = $units.TrimStart([char]0xFEFF)
$usings = [regex]::Matches(($units -join "`n"), '(?m)^using [\w.]+;') | ForEach-Object Value | Sort-Object -Unique
$source = (($defines + $usings) -join "`n") + "`n" + (($units -replace '(?m)^using [\w.]+;', '') -join "`n")
Add-Type -TypeDefinition $source -CompilerOptions @('/langversion:5','/nowarn:0649,0414,0169,0108')
exit [EtgMultiplayer.EtgMultiplayerPlugin]::Main()
