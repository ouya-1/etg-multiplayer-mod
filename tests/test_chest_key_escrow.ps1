#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = Join-Path $project ('build/chest-key-escrow-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $output
$source = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerEnvironment.cs')).Replace("`r`n", "`n")
$masterySource = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMasteryHiddenFloor.cs')).Replace("`r`n", "`n")
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ChestKeyEscrowFixture.cs'))
$cases = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'TruthChestTests.cs')).Replace("`r`n", "`n")
function Get-ProductSlice([string]$Text, [string]$Pattern) {
    $matches = [regex]::Matches($Text, $Pattern)
    if ($matches.Count -ne 1) { throw "Expected a unique slice: $Pattern" }
    $matches[0].Value
}
$parts = foreach ($name in @('ChestKeyInteractPrefix', 'SettleChestKey', 'HasChestKeyEscrow', 'CancelUnsentChestKeys',
    'TrySendQueuedEnvironmentRequest', 'RefundChestKeyEscrows', 'BuildEnvironmentRequestPacket', 'IsTerminalEnvironmentRequest',
    'TickEnvironmentSends', 'RefillEnvironmentSendTokens', 'RegisterEnvironmentRequest', 'HandleEnvironmentAck',
    'ClearPendingEnvironmentRequestsForObject', 'ClassifyEnvironmentRequest', 'TickEnvironmentRequests',
    'ChestRequestConnectionReady', 'ChestKeyEscrow', 'ClientEnvironmentRequest')) {
    Get-ProductSlice $source "(?ms)^        (?:private|public) [^;\r\n]*\b$name\b[^;{}]*\n        \{.*?^        \}"
}
$declarations = foreach ($name in @('MsgEnvironmentState', 'EnvironmentChest', 'EnvironmentOpened', 'EnvironmentMajor',
    'EnvironmentObject', 'EnvironmentMinor', 'EnvironmentDamaged', 'EnvironmentPacketSize', 'EnvironmentAckApplied',
    'EnvironmentAckTerminal', 'EnvironmentAckUnknown', 'EnvironmentAckBusy', 'EnvironmentLedgerRetryable',
    'EnvironmentRequestRetryInterval', 'EnvironmentRequestTotalTimeout', 'EnvironmentSendRatePerSecond', 'EnvironmentSendBurst',
    'PendingEnvironmentSendsCapacity', 'environmentSendTokens', 'environmentSendTokenAt', 'pendingEnvironmentSends',
    'pendingEnvironmentRequests', 'chestKeyEscrows', 'environmentRequestCounter', 'environmentSendsPaced',
    'environmentRequestRetries', 'environmentRequestExpired', 'environmentRequestAcks', 'environmentRequestUnknown',
    'EnvironmentRequestWait', 'EnvironmentRequestResend', 'EnvironmentRequestExpire')) {
    Get-ProductSlice $source "(?m)^        private [^;=\r\n]*\b$name\s*(?:=[^;]*)?;"
}
$clear = Get-ProductSlice $source '(?ms)^        private void ClearEnvironmentState\(\)\s*\n        \{.*?^        \}'
$clearStatements = [regex]::Matches($clear, '(?m)^\s*(?:RefundChestKeyEscrows\(\)|pendingEnvironment(?:Requests|Sends)\.Clear\(\));')
if ($clearStatements.Count -ne 3) { throw 'Missing chest-key reset statements' }
$world = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerWorld.cs'))
$worldSend = Get-ProductSlice $world '(?ms)^        private SendResult TrySendWorldPacketToPeer\([^)]*\)\s*\r?\n        \{.*?^        \}'
$parts = @($parts) + @($declarations) + @($worldSend, "private void FxResetChestRequests() { $($clearStatements.Value -join "`n") }")
$parts += Get-ProductSlice $masterySource '(?ms)^        private static bool RejectLockBrokenChestOpenPrefix\([^)]*\)\s*\n        \{.*?^        \}'
$caseMethods = foreach ($name in 'TestChestKeyEscrow','DeliverChestAck') {
    Get-ProductSlice $cases "(?ms)^        private static void $name\([^)]*\)\s*\n        \{.*?^        \}"
}
$product = $parts -join "`n"
$variants = @(
    @{name='candidate'},
    @{name='native-unlock'; before="else payer.KeyBullets--;`n            return false;";
        after="else payer.KeyBullets--;`n            return true;"; expected='paid interaction cannot call native Unlock'},
    @{name='clear-on-open'; before='&& !HasChestKeyEscrow(request.Key)'; after=''; expected='Opened before ACK keeps sent escrow'},
    @{name='no-refund'; before='if (status != EnvironmentAckApplied) escrow.Refund();'; after='if (status != EnvironmentAckApplied) GC.KeepAlive(status);';
        expected='Terminal restores exactly one normal key'},
    @{name='oversubscribe'; before='plugin.pendingEnvironmentSends.Count >= PendingEnvironmentSendsCapacity'; after='false';
        expected='full queue cannot debit a key'},
    @{name='broken-lock-prefix-bool'; before='__result = EnvironmentAckTerminal;'; after='__result = 0;';
        expected='lock-broken chest open prefix returns EnvironmentAckTerminal'}
)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
foreach ($variant in $variants) {
    $text = $product
    if ($variant.before) {
        if ([regex]::Matches($text, [regex]::Escape($variant.before)).Count -ne 1) { throw "Mutation anchor: $($variant.name)" }
        $text = $text.Replace($variant.before, $variant.after)
    }
    $prefix = Join-Path $output $variant.name
    $fixture.Replace('/*PRODUCT_MEMBERS*/', $text).Replace('/*CASE_METHODS*/', ($caseMethods -join "`n")) |
        Set-Content -LiteralPath "$prefix.cs" -Encoding utf8NoBOM
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$prefix.exe" "$prefix.cs" *> "$prefix.compile.log"
    if ($LASTEXITCODE -ne 0) { Get-Content "$prefix.compile.log"; throw "Compile failed: $prefix" }
    & "$prefix.exe" *> "$prefix.test.log"
    $exitCode = $LASTEXITCODE
    $result = Get-Content "$prefix.test.log" -Raw
    $pass = if ($variant.expected) { $exitCode -eq 1 -and $result.Contains('FAIL: ' + $variant.expected) } else { $exitCode -eq 0 }
    Write-Output "$($variant.name) pass=$pass exit=$exitCode $($result.Trim())"
    if (!$pass) { throw "Unexpected test result: $prefix" }
}
Write-Output "CHEST_KEY_ESCROW_EVIDENCE=$output"
