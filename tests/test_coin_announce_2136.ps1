#requires -Version 7
param([string]$OutputDirectory, [switch]$Mutations)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $env:TEMP ('etgm-2136-announce-' + [guid]::NewGuid().ToString('N'))
}
$null = New-Item -ItemType Directory -Path $out
Write-Output "COIN_ANNOUNCE_OUTPUT $out"
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)
$parts = [ordered]@{
    EtgMultiplayerCurrency = @(
        'AnnouncedCoin','RejectedCoinRef','AnnounceReceipt','AnnounceKey','WorldCoin','announcedCoins','pendingAnnounceSendQueue',
        'coinAnnounceScratchKeys','coinAnnounceDeadKeys','rejectedCoinObjects','rejectedCoinRefs','minUnadoptedCoinToken',
        'coinAnnounceRetryCursor','coinAnnounceLastWakeAt','rejectedCoinPruneAt','announcedByKey','announcedKeyOrder',
        'worldCoins','coinIdByObject','coinTerminals','incomeLedger','localCollectedMetaCoins',
        'CoinAnnounceRetryBudgetPerFrame','CoinAnnounceNewBudgetPerFrame','CoinAnnounceTotalBudgetPerFrame',
        'CoinAnnounceWakeThrottleSeconds','CoinAnnounceInactiveGraceSeconds','RejectedCoinPruneSeconds',
        'CoinTokenRingMod','CoinTokenRingHalf','IsValidCoinToken','IsCoinTokenBefore',
        'ObserveWorldCoin','ContainsAnnouncedCoin','HandleCoinAnnounce','PruneAnnounceKeys','HandleCoinAdopt',
        'TryCompleteAdoptedCoin','RecomputeMinUnadoptedCoinToken','TryWakeHeadOfLineAnnounce',
        'PruneRejectedCoinObjects','TickClientAnnounces','CurrencyPickupPrefix',
        'BuildCoinAnnounce','BuildCoinAdopt','CoinAnnounceKeyHistory','CoinAnnouncePacketSize','CoinAdoptPacketSize',
        'CoinAnnounceRetrySeconds','CoinPhaseGrounded','MsgCoinAnnounce','MsgCoinAdopt','MsgCoinGrant','CoinGrantPacketSize',
        'WorldCoinReset','ClearWorldCoins','CoinFlight','coinFlights'
    )
    EtgMultiplayerCoinNamespace = @('coinNamespace','StampCoinPacket','UnpackCoinPacket','AcceptCoinPacket')
    EtgMultiplayerWorldLoot = @('EvaluateGroundLootVerdict')
}
$members = foreach ($file in $parts.Keys) {
    $text = [IO.File]::ReadAllText((Join-Path $project "src/$file.cs"))
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $plugin = $root.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    foreach ($name in $parts[$file]) {
        $nodes = @($plugin.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one $file.$name" }
        $nodes[0].ToString()
    }
}
$product = 'using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    ($members -join "`n") + '}}'
$product = $product.Replace("`r`n", "`n")
$variants = @(@{ name = 'candidate'; old = ''; replacement = ''; failure = '' })
if ($Mutations) {
    $variants += @(
        @{ name = 'forget-rejection'; old = 'if (rejectedCoinObjects.Add(rejectedId))'; replacement = 'if (false)'; failure = 'rejected-object-not-reannounced' },
        @{ name = 'keep-rejection-pending'; old = "if (revision != 0u || announced.adoptedCoinId != 0u) return;`n                announcedCoins.Remove(token);"; replacement = 'if (revision != 0u || announced.adoptedCoinId != 0u) return;'; failure = 'rejection-retires-object-and-pending-without-credit' },
        @{ name = 'fifo-eviction'; old = 'if (receipt.Floor == hostFloorCounter) continue;'; replacement = ''; failure = 'old-accepted-token-never-remints' },
        @{ name = 'drop-rejection-receipt'; old = 'announcedByKey[key] = receipt;'; replacement = ''; failure = 'rejected-token-never-remints' },
        @{ name = 'token-high-watermark'; old = 'AnnounceReceipt existing;'; replacement = 'foreach (AnnounceKey seen in announcedByKey.Keys) if (seen.Participant == key.Participant && seen.Incarnation == key.Incarnation && seen.Token > token) return; AnnounceReceipt existing;'; failure = 'unseen-out-of-order-token-accepted' },
        @{ name = 'wrong-wallet-owner'; old = 'world.personalOwnerSlot = connection.assignedSlot;'; replacement = 'world.personalOwnerSlot = PersonalCoinRules.PersonalOwnerSlot(clientOrdinal);'; failure = 'wallet-owner-comes-from-connection' },
        @{ name = 'ignore-namespace'; old = 'if (acknowledgement || generation == coinNamespace) return true;'; replacement = 'if (true) return true;'; failure = 'old-namespace-request-cannot-mint' },
        @{ name = 'small-history-512'; old = 'CoinAnnounceKeyHistory = 4096;'; replacement = 'CoinAnnounceKeyHistory = 512;'; failure = 'token-513-accepted-after-expansion' },
        @{ name = 'capacity-destroys-coin'; old = 'coinAnnounceCapacityRejects++;'; replacement = 'coinAnnounceCapacityRejects++; SendWorldPacket(BuildCoinAdopt(token, 0u, 0u), connection.handle); return;'; failure = 'capacity-still-constrained-no-fifo' },
        @{ name = 'ignore-defer-backoff'; old = 'if (revision == 1u && announced.adoptedCoinId == 0u)'; replacement = 'if (false)'; failure = 'capacity-defer-preserves-coin-and-backs-off' }
    )
}
$results = @()
foreach ($variant in $variants) {
    $text = $product
    if ($variant.old) {
        if ([regex]::Matches($text, [regex]::Escape($variant.old)).Count -ne 1) { throw "Mutation anchor $($variant.name)" }
        $text = $text.Replace($variant.old, $variant.replacement)
    }
    $generated = Join-Path $out ($variant.name + '.cs')
    $exe = Join-Path $out ($variant.name + '.exe')
    [IO.File]::WriteAllText($generated, $text)
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -noconfig -utf8output -langversion:5 -optimize+ -nowarn:0649,0169,0414,0162 -r:System.dll -r:System.Core.dll `
        "-out:$exe" $generated (Join-Path $PSScriptRoot CoinAnnounce2136Tests.cs) `
        (Join-Path $project src/EtgMultiplayerIncome.cs) (Join-Path $project src/EtgMultiplayerPersonalCoinRules.cs) 2>&1 |
        Tee-Object -FilePath (Join-Path $out ($variant.name + '.compile.log'))
    if ($LASTEXITCODE) { throw "Compile failed: $($variant.name)" }
    $output = & $exe 2>&1
    $exitCode = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out ($variant.name + '.run.log')) -Encoding utf8
    $output | Select-String 'FAIL |SUMMARY'
    $passed = if ($variant.failure) { $exitCode -eq 1 -and ($output -ccontains ('FAIL ' + $variant.failure)) } else { $exitCode -eq 0 }
    $results += [ordered]@{ variant = $variant.name; exit = $exitCode; expectedFailure = $variant.failure; passed = $passed }
}
$results | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out result.json) -Encoding utf8
if ($results.passed -contains $false) { throw 'Coin announce regression/negative control failed' }
