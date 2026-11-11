param([switch]$Mutations, [string]$OutputDirectory, [string]$SourceDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $env:TEMP ('etgm-coin-claim-recovery-' + [guid]::NewGuid().ToString('N'))
}
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $SourceDirectory 'EtgMultiplayerCurrency.cs'
$income = Join-Path $SourceDirectory 'EtgMultiplayerIncome.cs'
$dependencies = @($income, (Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs'),
    (Join-Path $SourceDirectory 'EtgMultiplayerReliableStream.cs'))
$fixture = Join-Path $PSScriptRoot 'CoinClaimRecoveryTests.cs'
# #239 A: the shared global-nearest attract strategy lives in its own product file. The extraction is
# optional on disk so a missing implementation surfaces as the fixture's compile error (the red step),
# not as a script-level missing-file error that could be mistaken for a harness problem.
$attract = Join-Path $SourceDirectory 'EtgMultiplayerCoinAttract.cs'
$attractBody = if (Test-Path -LiteralPath $attract) { [IO.File]::ReadAllText($attract) } else { '' }
$body = [IO.File]::ReadAllText($source)
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($name in @('WorldCoin','NextCoinClaimId','BeginLocalCoinClaim','ResetCoinPickupLatch',
    'ShouldLogCoinClaim','ReleaseRejectedCoinClaim','HandleCoinClaim','HandleCoinResult',
    'BuildCoinClaim','BuildCoinResult','GrantTeamIncome','RecordAndSendClaimAnswer','FinishCoin',
    'RecordCoinClaimAccepted')) {
    $found = [regex]::Matches($body, '(?ms)^        private [^\r\n]*\b' + $name + '(?:\([^\r\n]*\))?\r?\n        \{.*?^        \}')
    if ($found.Count -ne 1) { throw "Method/type extraction mismatch: $name" }
    $pieces.Add($found[0].Value)
}
$retry = [regex]::Matches($body, '(?ms)^            if \(IsClient && clientClaims.Count > 0\)\r?\n            \{.*?^            \}')
if ($retry.Count -ne 1) { throw 'Claim retry block extraction mismatch' }
$pieces.Add('private void TickClaimBlock(float now) { ' + $retry[0].Value + ' }')
foreach ($name in @('CoinPhaseGrounded','CoinPhaseCollected','CoinClaimRetrySeconds','CoinRejectedTouchRetrySeconds',
    'CoinClaimPacketSize','CoinResultPacketSize','CoinClaimMaxDistanceSq','CoinClaimPoseFreshSeconds',
    'CoinClaimAttemptBudget','CoinClaimSlowRetrySeconds','MsgCoinClaim','MsgCoinResult')) {
    $found = [regex]::Matches($body, '(?m)^        private const [^\r\n]*\b' + $name + ' = [^\r\n]*;')
    if ($found.Count -ne 1) { throw "Constant extraction mismatch: $name" }
    $pieces.Add($found[0].Value)
}
if ($attractBody.Length -gt 0) {
    foreach ($name in @('CoinAttractCandidate', 'CoinAttractNearer', 'PickCoinAttractSlot')) {
        $found = [regex]::Matches($attractBody, '(?ms)^        private (?:struct|static bool|static int) [^\r\n]*\b' + $name + '(?:\([^\r\n]*\))?\r?\n        \{.*?^        \}')
        if ($found.Count -ne 1) { throw "Attract extraction mismatch: $name" }
        $pieces.Add($found[0].Value)
    }
    foreach ($name in @('CoinAttractSwitchMargin', 'CoinAttractPoseFreshSeconds', 'CoinAttractMaxCandidates')) {
        $found = [regex]::Matches($attractBody, '(?m)^        private const (?:float|int) [^\r\n]*\b' + $name + ' = [^\r\n]*;')
        if ($found.Count -ne 1) { throw "Attract constant extraction mismatch: $name" }
        $pieces.Add($found[0].Value)
    }
}
$pieces.Add('private const int Magic = 123; private const byte ProtocolRevision = 91; } }')
$text = $pieces -join "`r`n"
$extracted = Join-Path $run 'CoinProductMethods.cs'
[IO.File]::WriteAllText($extracted, $text)
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $run 'CoinClaimRecoveryTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted @dependencies $fixture 2>&1 |
    Tee-Object -FilePath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Coin recovery test compilation failed: $run" }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Coin recovery regression failed: $run" }
$mutants = @()
if ($Mutations) {
    $cases = @(
        @('no-entity-release', 'if (txn.State == CoinClaimTransaction.Rejected) ReleaseRejectedCoinClaim(txn);', ''),
        @('no-native-latch-release', 'ResetCoinPickupLatch(coin.pickup);', ''),
        @('no-cooldown', 'if (Time.unscaledTime < coin.claimRetryAt)', 'if (false)'),
        @('no-pending-owner', 'if (pending.CoinId == txn.CoinId) return;', '{ }'),
        @('unbounded-logging', 'if (coinClaimLogBurst >= 8 && now < coinClaimLogNextAt) return false;', ''),
        @('no-namespace-check', 'CoinClaimIdNamespace.SlotOf(claimId) != connection.assignedSlot', 'false'),
        @('retry-at-coin', 'BuildCoinClaim(txn.CoinId, txn.ClaimId, claimer.CenterPosition)', 'BuildCoinClaim(txn.CoinId, txn.ClaimId, worldCoins[txn.CoinId].position)'),
        @('no-duplicate-retirement', 'if (known)', 'if (false)'),
        # #239 A: the attract strategy is the code under test; each surviving mutation below must
        # be rejected by the fixture's strategy checks (target selection, hysteresis, no fabrication).
        @('attract-ignore-local', 'if (hasLocalPlayer && localSlot >= 0)', 'if (false && hasLocalPlayer && localSlot >= 0)'),
        @('attract-ignore-remote', 'if (candidate.slot < 0 || candidate.slot == localSlot) continue;', 'if (true) continue;'),
        @('attract-no-hysteresis', 'if (currentDistance < float.MaxValue && bestDistance + switchMargin > currentDistance) return currentSlot;', 'if (false) return currentSlot;'),
        @('attract-fabricate-target', 'if (bestSlot < 0) return -1;', 'if (bestSlot < 0) return 0;'),
        @('attract-margin-not-hysteresis', 'private const float CoinAttractSwitchMargin = 2f;', 'private const float CoinAttractSwitchMargin = 0f;')
    )
    foreach ($case in $cases) {
        if (-not $text.Contains($case[1])) { throw "Mutation target absent: $($case[0])" }
        $mutated = Join-Path $run ($case[0] + '.cs')
        [IO.File]::WriteAllText($mutated, $text.Replace($case[1], $case[2]))
        $mutantExe = Join-Path $run ($case[0] + '.exe')
        & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutated @dependencies $fixture *> (Join-Path $run ($case[0] + '-compile.log'))
        if ($LASTEXITCODE -ne 0) { throw "Mutant must compile: $($case[0])" }
        & $mutantExe *> (Join-Path $run ($case[0] + '-result.log'))
        if ($LASTEXITCODE -eq 0) { throw "Surviving mutation: $($case[0])" }
        $mutants += $case[0]
    }
}
[ordered]@{
    passed = $true
    scope = 'Actual extracted product handlers and income domain; stub native entities, transport and wallet application; no Unity/Harmony runtime.'
    rejectedMutants = $mutants
    nativeUnityExecution = $false
    inputs = @($source, $fixture, $PSCommandPath) + $dependencies +
        @($attract | Where-Object { Test-Path -LiteralPath $_ })
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Output "COIN_RECOVERY_EVIDENCE $run"
