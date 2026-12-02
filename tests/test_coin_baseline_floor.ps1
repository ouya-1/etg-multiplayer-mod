#requires -Version 7
# One offline UDP arrival schedule; compile in memory. No game, sockets, local/ or disk output.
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
    EtgMultiplayerCurrency = @('IncomeApplicationReady','IncomeDomainProvider','IncomeDomainReady','OnIncomeRecoveryCancelled',
        'HandleCoinBaseline','ValidateLiveCoinBaselineRows','InstallIncomeBaseline','TryPrepareBaselineCoinState',
        'InstallBaselineCoinState','ApplyLiveCoinBaseline','BuildCoinBaseline','baselineIdFrom','SyntheticCommit','CommitContentHash',
        'CoinWirePose','FollowCoinWirePose','CreateCoinReplica','DestroyCoinReplica','RetireCoinView','StartCoinFlight',
        'HandleCoinGrant','BuildCoinGrant','ApplyIncomeCommit','HoldCoinGrant','WalletAckState','RequestIncomeBaseline',
        'WorldCoin','CoinFlight','AnnouncedCoin','worldCoins','coinIdByObject','coinFlights','clientClaims','announcedCoins',
        'pendingCoinExpirations','MsgCoinBaseline','MsgCoinGrant','CoinGrantPacketSize','CoinBaselineCoinSize','CoinPhaseGrounded',
        'CoinBaselineRequestSeconds','coinBaselineRequestAt','CoinWirePoseDeadZone','CoinWirePoseDeadZoneSq','AckNeedBaseline')
    EtgMultiplayerCoinNamespace = @('coinNamespace','installingCoinNamespace','replacingCoinNamespace','StampCoinPacket','UnpackCoinPacket','AcceptCoinPacket')
    EtgMultiplayerMod = @('BeginRecoveryBarrier','TickRecoveryBarrier','RecoveryNamespaceMatches','RecoveryBaselineReady')
    EtgMultiplayerWorld = @('HandleWorldEnvelope','WrapWithScope','WrapRunPacket','WorldEnvelopeSize')
}
$methods = foreach ($file in $members.Keys) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product $file)).GetRoot()
    $plugin = $root.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    if ($file -eq 'EtgMultiplayerMod') {
        $dispatch = $plugin.Members | Where-Object { $_.Identifier.ValueText -ceq 'HandleWorldPacket' }
        $branches = foreach ($op in @('MsgCoinBaseline','MsgCoinGrant')) {
            $branch = @($dispatch.DescendantNodes() | Where-Object { $_.Condition -and $_.Condition.ToString() -ceq "type == $op" })
            if ($branch.Count -ne 1) { throw "Expected one dispatch branch for $op" }
            "if ($($branch[0].Condition)) $($branch[0].Statement)"
        }
        "private void HandleWorldPacket(byte[] data, PeerHandle from) { byte type = data[4]; $($branches -join ' else ') else throw new InvalidOperationException(); }"
    }
    foreach ($name in $members[$file]) {
        $node = @($plugin.Members | Where-Object {
            if ($_.Declaration) { return $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
            $_.Identifier.ValueText -ceq $name
        })
        if ($node.Count -ne 1) { throw "Expected one $file.$name" }
        $node[0].ToString()
    }
}
$units = @('EtgMultiplayerCoinBaselineWire','EtgMultiplayerCoinBaselineTransfer','EtgMultiplayerIncome',
    'EtgMultiplayerRecoveryReadiness','EtgMultiplayerProtocol','EtgMultiplayerReliableStream','EtgMultiplayerMetaCoinRules',
    'EtgMultiplayerTransport') | ForEach-Object { Read-Product $_ }
if ($units[0].Contains('PacketSlice')) { $units += Read-Product 'EtgMultiplayerPacketSlice' }
$units += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($methods -join "`n") + '}}'
$units += @('RecoveryPluginTests','RecoveryLiveCoinTests','CoinBaselineFloorTests') | ForEach-Object {
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot "$_.cs"))
}
$units = $units.TrimStart([char]0xFEFF)
$usings = [regex]::Matches(($units -join "`n"), '(?m)^using [\w.]+;') | ForEach-Object Value | Sort-Object -Unique
$source = ($usings -join "`n") + "`n" + (($units -replace '(?m)^using [\w.]+;', '') -join "`n")
Add-Type -TypeDefinition $source -CompilerOptions @('/define:RECOVERY_LIVE_COINS','/nowarn:0649,0414,0169')
exit [EtgMultiplayer.EtgMultiplayerPlugin]::RunCoinFloorArrival()
