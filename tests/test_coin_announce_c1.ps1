#requires -Version 7.0
param([string]$OutputDirectory, [switch]$NegativeControls)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $env:TEMP ('etgm-c1-announce-' + [guid]::NewGuid().ToString('N'))
}
$null = New-Item -ItemType Directory -Force -Path $out
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)
$parts = [ordered]@{
    EtgMultiplayerCurrency = @(
        'AnnouncedCoin','RejectedCoinRef','AnnounceReceipt','AnnounceWindow','WorldCoin','announcedCoins','pendingAnnounceSendQueue',
        'coinAnnounceScratchKeys','coinAnnounceDeadKeys','rejectedCoinObjects','rejectedCoinRefs','minUnadoptedCoinToken',
        'coinAnnounceRetryCursor','coinAnnounceLastWakeAt','rejectedCoinPruneAt','announceWindows','announcePruneScratch','announceBucketPruneScratch',
        'worldCoins','coinIdByObject','coinTerminals','incomeLedger','localCollectedMetaCoins',
        'CoinAnnounceRetryBudgetPerFrame','CoinAnnounceNewBudgetPerFrame','CoinAnnounceTotalBudgetPerFrame',
        'CoinAnnounceWakeThrottleSeconds','CoinAnnounceInactiveGraceSeconds','RejectedCoinPruneSeconds',
        'CoinTokenRingMod','CoinTokenRingHalf','IsValidCoinToken','IsCoinTokenBefore',
        'ObserveWorldCoin','ContainsAnnouncedCoin','HandleCoinAdopt',
        'TryCompleteAdoptedCoin','RecomputeMinUnadoptedCoinToken','TryWakeHeadOfLineAnnounce',
        'PruneRejectedCoinObjects','TickClientAnnounces',
        'BuildCoinAnnounce','BuildCoinAdopt','MaxActiveAnnounceWindow','CoinAnnouncePacketSize','CoinAdoptPacketSize',
        'CoinAnnounceRetrySeconds','CoinPhaseGrounded','MsgCoinAnnounce','MsgCoinAdopt','MsgCoinGrant','CoinGrantPacketSize',
        'WorldCoinReset','ClearWorldCoins','CoinFlight','coinFlights'
    )
    EtgMultiplayerCoinNamespace = @('coinNamespace','StampCoinPacket','UnpackCoinPacket','AcceptCoinPacket')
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
$product = ('using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    ($members -join "`n") + '}}').Replace("`r`n", "`n")

$variants = @(@{ name = 'candidate'; old = ''; replacement = ''; failure = '' })
if ($NegativeControls) {
    $variants += @(
        @{ name = 'c1-1-no-budget'; old = "&& newSent < CoinAnnounceNewBudgetPerFrame`n                && sentThisFrame < CoinAnnounceTotalBudgetPerFrame"; replacement = ''; failure = 'C1-1-per-frame-budget-capped-at-24' },
        @{ name = 'c1-3-no-hol-wake'; old = 'TryWakeHeadOfLineAnnounce(token, Time.unscaledTime);'; replacement = ''; failure = 'C1-3-hol-wake-pulls-head-nextAttemptAt' },
        @{ name = 'c1-4-resend-adopted'; old = 'if (announced.adoptedCoinId != 0u || announced.initialSendPending) continue;'; replacement = 'if (announced.initialSendPending) continue;'; failure = 'C1-4-adopted-never-resends-announce' },
        @{ name = 'c1-5-immediate-inactive-drop'; old = 'else if (now - announced.inactiveSince >= CoinAnnounceInactiveGraceSeconds)'; replacement = 'else if (true)'; failure = 'C1-5-transient-inactive-under-3s-retained' },
        @{ name = 'c1-6-skip-rejected-prune'; old = 'PruneRejectedCoinObjects(now);'; replacement = ''; failure = 'C1-6-rejected-reclaimed-within-1s' }
    )
}
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
foreach ($v in $variants) {
    $text = $product
    if ($v.old) {
        if ([regex]::Matches($text, [regex]::Escape($v.old)).Count -ne 1) { throw "Mutation anchor $($v.name)" }
        $text = $text.Replace($v.old, $v.replacement)
    }
    $gen = Join-Path $out ($v.name + '.cs')
    $exe = Join-Path $out ($v.name + '.exe')
    [IO.File]::WriteAllText($gen, $text)
    & $compiler -nologo -noconfig -utf8output -langversion:5 -nowarn:0649,0169,0414,0162 -r:System.dll -r:System.Core.dll `
        "-out:$exe" $gen (Join-Path $PSScriptRoot CoinAnnounceC1Tests.cs) `
        (Join-Path $project src/EtgMultiplayerIncome.cs) (Join-Path $project src/EtgMultiplayerPersonalCoinRules.cs)
    if ($LASTEXITCODE -ne 0) { throw "Compile failed: $($v.name)" }
    $output = @(& $exe 2>&1)
    $ec = $LASTEXITCODE
    if ($v.name -eq 'candidate') {
        $output | ForEach-Object { Write-Output $_ }
        if ($ec -ne 0) { throw "Candidate failed" }
    } else {
        if ($ec -ne 1 -or !($output -ccontains ('FAIL ' + $v.failure))) {
            throw "Negative control not caught: $($v.name) exit=$ec out=$($output -join '; ')"
        }
        Write-Output "NEGATIVE $($v.name) caught"
    }
}
Write-Output "C1-ALL-PASSED"
