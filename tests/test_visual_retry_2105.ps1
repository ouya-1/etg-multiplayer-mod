#requires -Version 7.0
param([string]$OutputDirectory)
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$project = Split-Path -Parent $PSScriptRoot
$src = Join-Path $project 'src'
$run = New-OfflineFixture $OutputDirectory 'etgm-2105-visual-'
$extract = Join-Path $project 'tools/extract_product_members.ps1'
$old = Join-Path $run.Scratch 'baseline'
$null = New-Item -ItemType Directory -Path $old
try {
    foreach ($file in @('EtgMultiplayerCurrency.cs', 'EtgMultiplayerPlayerBurnBurst.cs')) {
        $content = & git -C $project show "2957d096:src/$file"
        if ($LASTEXITCODE -ne 0) { throw "Missing baseline $file" }
        [IO.File]::WriteAllLines((Join-Path $old $file), [string[]]$content)
    }
    $baselineCurrency = [IO.File]::ReadAllText((Join-Path $old 'EtgMultiplayerCurrency.cs'))
    $block = [regex]::Matches($baselineCurrency, '(?ms)^            if \(hosting && now - coinSpawnResendAt > CoinSpawnResendSeconds\).*?^            \}')
    if ($block.Count -ne 1) { throw 'Baseline coin resend block not unique' }
    $oldCoin = Join-Path $run.Scratch 'BaselineCoinTick.cs'
    [IO.File]::WriteAllText($oldCoin, "using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private void ResendGroundedCoinSpawns(float now) {`n" + $block[0].Value + "`n}}}")
    $shared = Join-Path $run.Scratch 'SharedWire.cs'
    & $extract -Source $src -Out $shared -Members @{
        'EtgMultiplayerCoinNamespace.cs' = @('coinNamespace', 'StampCoinPacket')
        'EtgMultiplayerWorld.cs' = @('WrapPoseForOrigin')
    }
    $dependencies = @('EtgMultiplayerMetaCoinRules.cs', 'EtgMultiplayerPlayerBurnBurstWire.cs',
        'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerTransport.cs') |
        ForEach-Object { Join-Path $src $_ }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    foreach ($mode in @('baseline', 'candidate')) {
        $source = if ($mode -eq 'baseline') { $old } else { $src }
        $generated = Join-Path $run.Scratch "$mode.cs"
        & $extract -Source $source -Out $generated -Members @{
            'EtgMultiplayerCurrency.cs' = @('WorldCoin', 'worldCoins', 'MsgCoinSpawn', 'CoinSpawnPacketSize',
                'CoinPhaseGrounded', 'CoinSpawnResendSeconds', 'CoinSpawnResendWindowSeconds', 'CoinSpawnResendBudget',
                'coinSpawnResendAt', 'coinSpawnResends', 'BuildCoinSpawn', 'CoinWirePose',
                '?coinSpawnResendAfter', '?coinSpawnResendIds', '?ResendGroundedCoinSpawns')
            'EtgMultiplayerPlayerBurnBurst.cs' = @('PlayerBurnBurstPending', '?PlayerBurnBurstTarget', 'PlayerBurnBurstQueueLimit',
                '?PlayerBurnBurstTtl', '?PlayerBurnBurstRetryMin', '?PlayerBurnBurstRetryMax', '?playerBurnBurstWakeAt',
                'playerBurnBurstQueue', 'playerBurnBurstSeen', 'playerBurnBurstBlockedTargets', '?playerBurnBurstExpired',
                'playerBurnBurstQueueFull', 'playerBurnBurstSent', 'playerBurnBurstSendFailed', 'playerBurnBurstSendNotConnected',
                'EnqueuePlayerBurnBurst', 'TickPlayerBurnBurst', 'ClearPlayerBurnBurst', 'ClearPlayerBurnBurstSlot')
        }
        $exe = Join-Path $run.Scratch "$mode.exe"
        $arguments = @('-nologo', '-noconfig', '-codepage:65001', '-utf8output', '-langversion:5', '-optimize+',
            '-r:System.dll', '-r:System.Core.dll', "-out:$exe", $shared, $generated, (Join-Path $PSScriptRoot 'VisualRetry2105Tests.cs'))
        if ($mode -eq 'baseline') { $arguments += @('-define:BASELINE', $oldCoin) }
        $build = Invoke-OfflineFixtureProcess $run $compiler ($arguments + $dependencies) "$mode-compile"
        if ($build.ExitCode -ne 0) { throw $build.Text }
        $test = Invoke-OfflineFixtureProcess $run $exe @() $mode
        Write-Output $test.Text
        if ($test.ExitCode -ne 0) { throw "VISUAL_RETRY_2105 failed: $mode" }
    }
} finally {
    Remove-OfflineFixtureScratch $run
}
