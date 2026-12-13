#requires -Version 7
# Offline regression test for cross-session and cross-branch coin terminal ledger resets.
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

if ((Read-Product 'EtgMultiplayerCurrency').Contains('new StatsBytes')) {
    $members['EtgMultiplayerCombat'] = @('StatsBytes')
}

$extracted = foreach ($file in $members.Keys) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product $file)).GetRoot()
    $plugin = $root.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    foreach ($name in $members[$file]) {
        $node = @($plugin.Members | Where-Object {
            if ($_.Declaration) { return $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
            $_.Identifier.ValueText -ceq $name
        })
        if ($name -eq 'rejectedCoinObjects' -and $node.Count -eq 0) { continue }
        if ($node.Count -ne 1) { throw "Expected one $file.$name, found $($node.Count)" }
        $node[0].ToString()
    }
}

$units = @('EtgMultiplayerCoinBaselineWire','EtgMultiplayerIncome','EtgMultiplayerRecoveryReadiness',
    'EtgMultiplayerProtocol','EtgMultiplayerReliableStream','EtgMultiplayerMetaCoinRules','EtgMultiplayerPersonalCoinRules','EtgMultiplayerTransport') |
    ForEach-Object { Read-Product $_ }
if ($units[0].Contains('PacketSlice')) { $units += Read-Product 'EtgMultiplayerPacketSlice' }
$units += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($extracted -join "`n") + '}}'
$units += [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CrossSessionCoinResetTests.cs'))
$units = $units.TrimStart([char]0xFEFF)
$usings = [regex]::Matches(($units -join "`n"), '(?m)^using [\w.]+;') | ForEach-Object Value | Sort-Object -Unique
$source = ($usings -join "`n") + "`n" + (($units -replace '(?m)^using [\w.]+;', '') -join "`n")
Add-Type -TypeDefinition $source -CompilerOptions @('/nowarn:0649,0414,0169,0108')
exit [EtgMultiplayer.EtgMultiplayerPlugin]::Main()
