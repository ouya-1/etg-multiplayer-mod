param([string]$OutputDirectory, [string]$SourceRevision, [switch]$ExpectFailures, [switch]$DropBindingGate)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$sourceRoot = Join-Path $project 'src'
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $tempRoot ('etgm-r9-economy-claims-' + [guid]::NewGuid().ToString('N'))
}
if (-not $run.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $run)) { throw 'Use a new output directory under TEMP.' }
for ($ancestor = Split-Path -Parent $run; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
    if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Reparse output ancestor: $ancestor"
    }
}
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
$generated = [Collections.Generic.List[string]]::new()
Write-Output "R9_ECONOMY_OUTPUT $run"
try {
    $body = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerCurrency.cs'))
    $income = Join-Path $sourceRoot 'EtgMultiplayerIncome.cs'
    if ($SourceRevision) {
        foreach ($fileName in @('EtgMultiplayerCurrency.cs', 'EtgMultiplayerIncome.cs')) {
            $content = & git -C $project show "${SourceRevision}:src/$fileName"
            if ($LASTEXITCODE -ne 0) { throw "Cannot read $fileName at $SourceRevision" }
            $path = Join-Path $run $fileName
            $generated.Add($path)
            [IO.File]::WriteAllText($path, ($content -join "`n") + "`n")
        }
        $body = [IO.File]::ReadAllText((Join-Path $run 'EtgMultiplayerCurrency.cs'))
        $income = Join-Path $run 'EtgMultiplayerIncome.cs'
    }
    if ($DropBindingGate) {
        $gate = 'if (currentEnvelopeBinding != connection.originBinding) return;'
        if (-not $body.Contains($gate)) { throw 'Binding gate mutation target absent.' }
        $body = $body.Replace($gate + "`r`n", '').Replace($gate + "`n", '')
    }
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in @('WorldCoin', 'NextCoinClaimId', 'BeginLocalCoinClaim', 'ResetCoinPickupLatch',
        'ShouldLogCoinClaim', 'ReleaseRejectedCoinClaim', 'HandleCoinClaim', 'HandleCoinResult',
        'BuildCoinClaim', 'BuildCoinResult', 'GrantTeamIncome', 'RecordAndSendClaimAnswer', 'FinishCoin',
        'RecordCoinClaimAccepted', 'MetaClaimResend', 'CoinRemoveResend', 'PendingIncomeCommit',
        'AnnouncedCoin', 'CoinFlight', 'OnNativeMetaPickup', 'HostAnnounceCoinRemoval',
        'BuildCoinRemove', 'HandleCoinRemove', 'DestroyCoinReplica', 'TickCurrency', 'SyntheticCommit')) {
        $found = [regex]::Matches($body, '(?ms)^        private [^\r\n]*\b' + $name + '(?:\([^\{]*?\))?\r?\n        \{.*?^        \}')
        if ($found.Count -ne 1) { throw "Product member extraction mismatch: $name" }
        $pieces.Add($found[0].Value)
    }
    if ($body.Contains('private void ResendGroundedCoinSpawns(')) {
        $found = [regex]::Match($body, '(?ms)^        private void ResendGroundedCoinSpawns\([^\r\n]*\)\r?\n        \{.*?^        \}')
        $pieces.Add($found.Value)
        foreach ($name in @('coinSpawnResendAfter', 'coinSpawnResendIds')) {
            $field = [regex]::Match($body, '(?m)^        private [^\r\n]*\b' + $name + '\b[^\r\n]*;')
            if (-not $field.Success) { throw "Product field extraction mismatch: $name" }
            $pieces.Add($field.Value)
        }
    }
    if ($body.Contains('private sealed class PendingPersonalCoinCredit')) {
        foreach ($pattern in @('(?ms)^        private sealed class PendingPersonalCoinCredit\r?\n        \{.*?^        \}',
            '(?ms)^        private readonly Dictionary<uint, PendingPersonalCoinCredit> pendingPersonalCoinCredits =.*?;')) {
            $found = [regex]::Matches($body, $pattern)
            if ($found.Count -ne 1) { throw 'Personal credit projection mismatch' }
            $pieces.Add($found[0].Value)
        }
    }
    foreach ($name in @('CoinPhaseGrounded', 'CoinPhaseCollected', 'CoinClaimRetrySeconds', 'CoinRejectedTouchRetrySeconds',
        'CoinClaimPacketSize', 'CoinResultPacketSize', 'CoinClaimMaxDistanceSq', 'CoinClaimPoseFreshSeconds',
        'CoinClaimAttemptBudget', 'CoinClaimSlowRetrySeconds', 'MsgCoinClaim', 'MsgCoinResult',
        'CoinRemovePacketSize', 'MsgCoinRemove', 'CoinRemoveResendSeconds', 'CoinSpawnResendSeconds',
        'CoinDeliveryAttemptBudget', 'CoinDeliverySlowRetrySeconds', 'CoinAnnounceRetrySeconds',
        'CoinBaselineRequestSeconds', 'CoinExpiryScanSeconds', 'CoinSpawnResendBudget',
        'CoinSpawnResendWindowSeconds', 'CoinSnapshotSeconds', 'CoinFlightSeconds')) {
        $found = [regex]::Matches($body, '(?m)^        private const [^\r\n]*\b' + $name + ' = [^\r\n]*;')
        if ($found.Count -ne 1) { throw "Product constant extraction mismatch: $name" }
        $pieces.Add($found[0].Value)
    }
    $attract = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerCoinAttract.cs'))
    foreach ($name in @('CoinAttractCandidate', 'CoinAttractNearer', 'PickCoinAttractSlot')) {
        $found = [regex]::Matches($attract, '(?ms)^        private (?:struct|static bool|static int) [^\r\n]*\b' + $name + '(?:\([^\r\n]*\))?\r?\n        \{.*?^        \}')
        if ($found.Count -ne 1) { throw "Product attract extraction mismatch: $name" }
        $pieces.Add($found[0].Value)
    }
    foreach ($name in @('CoinAttractSwitchMargin', 'CoinAttractPoseFreshSeconds', 'CoinAttractMaxCandidates')) {
        $found = [regex]::Matches($attract, '(?m)^        private const (?:float|int) [^\r\n]*\b' + $name + ' = [^\r\n]*;')
        if ($found.Count -ne 1) { throw "Product attract constant extraction mismatch: $name" }
        $pieces.Add($found[0].Value)
    }
    $pieces.Add('private const int Magic = 123; private const byte ProtocolRevision = 91; } }')
    $extracted = Join-Path $run 'ClaimProductMethods.cs'
    $generated.Add($extracted)
    [IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $framework = Split-Path -Parent $compiler
    $executable = Join-Path $run 'R9EconomyClaims.exe'
    $generated.Add($executable)
    $dependencies = @($income, (Join-Path $sourceRoot 'EtgMultiplayerProtocol.cs'),
        (Join-Path $sourceRoot 'EtgMultiplayerReliableStream.cs'),
        (Join-Path $sourceRoot 'EtgMultiplayerMetaCoinRules.cs'),
        (Join-Path $sourceRoot 'EtgMultiplayerPersonalCoinRules.cs'),
        (Join-Path $PSScriptRoot 'CoinClaimRecoveryTests.cs'),
        (Join-Path $PSScriptRoot 'r9-economy-claim-incarnation.cs'))
    & $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$executable" '-main:EtgMultiplayer.R9EconomyClaimEntry' `
        "-r:$framework\System.dll" "-r:$framework\System.Core.dll" $extracted @dependencies 2>&1 |
        Tee-Object -FilePath (Join-Path $run 'compile.log')
    if ($LASTEXITCODE -ne 0) { throw "R9 economy fixture compilation failed: $run" }
    & $executable 2>&1 | Tee-Object -FilePath (Join-Path $run 'result.log')
    $executionExit = $LASTEXITCODE
    $lastLine = Get-Content -LiteralPath (Join-Path $run 'result.log') | Select-Object -Last 1
    if ($lastLine -notmatch '^R9-ECONOMY checks=(\d+) failures=(\d+)$') {
        throw "R9 economy fixture did not finish: $run"
    }
    $checks = [int]$Matches[1]
    $failures = [int]$Matches[2]
    [ordered]@{
        sourceRevision = if ($SourceRevision) { $SourceRevision } else { 'worktree' }
        checks = $checks
        failures = $failures
        executionExit = $executionExit
        negativeControl = [bool]$ExpectFailures
        bindingGateRemoved = [bool]$DropBindingGate
        scope = 'Actual extracted claim/result/grant/finish methods and full income domain; existing native, transport and wallet-application stand-ins. No Unity or game execution.'
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
    if ($ExpectFailures) {
        if ($executionExit -ne 1 -or $failures -lt 1) { throw 'Old-source negative control did not detect the defect.' }
    } elseif ($executionExit -ne 0 -or $failures -ne 0) { throw "R9 economy regression failed: $run" }
} finally {
    $blocked = [Collections.Generic.List[string]]::new()
    for ($ancestor = $run; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            $blocked.Add("Reparse output ancestor: $ancestor")
        }
    }
    if ((Get-Acl -LiteralPath $run).Owner -ne $owner) { $blocked.Add('Output owner changed.') }
    foreach ($path in $generated) {
        if ([IO.Path]::GetFullPath($path) -ne $path -or (Split-Path -Parent $path) -ne $run) {
            $blocked.Add("Generated path outside the output directory: $path")
        }
        if (Test-Path -LiteralPath $path) {
            $item = Get-Item -LiteralPath $path -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $path).Owner -ne $owner) { $blocked.Add("Unowned/reparse output: $path") }
        }
    }
    foreach ($process in @(Get-Process)) {
        if ($process.Path -and $process.Path.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)) {
            $blocked.Add("Live output process: $($process.Id)")
        }
    }
    if ($blocked.Count) {
        $blocked | Set-Content -LiteralPath (Join-Path $run 'cleanup.log') -Encoding utf8
        Write-Warning "Generated-file cleanup blocked: $run\cleanup.log"
    } else {
        foreach ($path in $generated) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        'Removed this invocation''s generated source copies and EXE; kept compile/result logs and result.json.' |
            Set-Content -LiteralPath (Join-Path $run 'cleanup.log') -Encoding utf8
    }
}
