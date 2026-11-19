param(
    [string]$OutputDirectory = '',
    [switch]$NegativeControl
)
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$project = Split-Path -Parent $PSScriptRoot
$run = New-OfflineFixture $OutputDirectory 'etgm-steam-evidence-managed-'
$result = [ordered]@{
    issue = 1282; status = 'running'; cleanup = 'pending'; runs = $run.Runs
    boundary = 'Actual managed adapter and PairHost; fake bridge only. No Steam, game or WINDOW.'
}
$failure = $null
try {
    $common = @('EtgMultiplayerTransport.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
        'EtgMultiplayerTransportPolicy.cs', 'EtgMultiplayerWorkScheduler.cs', 'EtgMultiplayerBaselineTransfer.cs',
        'EtgMultiplayerSteamSocketsNative.cs') | ForEach-Object { Join-Path $project ('src/' + $_) }
    $adapter = Join-Path $project 'src/EtgMultiplayerSteamSocketsTransport.cs'
    $pair = @('native/steamnet_bridge/managed/SteamPairSession.cs', 'native/steamnet_bridge/managed/SteamPairHost.cs',
        'tests/steam-sockets/FakeBridgeExports.cs', 'tests/steam-pair/SteamPairTests.cs',
        'tests/steam-pair/QueueStatsFreshnessTests.cs') | ForEach-Object { Join-Path $project $_ }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $flags = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5', '-platform:x64',
        '-target:exe', '-r:System.dll', '-r:System.Core.dll', '-r:System.Web.Extensions.dll')
    $labels = if ($NegativeControl) { @('candidate', 'stale-reading-control', 'host-cutoff-control') } else { @('candidate') }
    foreach ($label in $labels) {
        $source = $adapter
        $pairSources = $pair
        if ($label -eq 'stale-reading-control') {
            $source = Join-Path $run.Scratch 'SteamSocketsTransport.cs'
            $text = [IO.File]::ReadAllText($adapter)
            $condition = ' || record.LastSuccessfulStatsSeconds < notBeforeSeconds'
            if (-not $text.Contains($condition)) { throw 'Freshness negative-control target missing.' }
            [IO.File]::WriteAllText($source, $text.Replace($condition, ''))
        }
        if ($label -eq 'host-cutoff-control') {
            $hostSource = Join-Path $project 'native/steamnet_bridge/managed/SteamPairHost.cs'
            $text = [IO.File]::ReadAllText($hostSource)
            $pattern = 'out unacked,\s+drainStartedAt\);'
            if ([regex]::Matches($text, $pattern).Count -ne 1) { throw 'Host cutoff negative-control target missing.' }
            $mutant = Join-Path $run.Scratch 'SteamPairHost.cs'
            [IO.File]::WriteAllText($mutant, [regex]::Replace($text, $pattern, 'out unacked);'))
            $pairSources = @($pair | Where-Object { $_ -ne $hostSource }) + @($mutant)
        }
        $exe = Join-Path $run.Scratch ($label + '.exe')
        $compile = Invoke-OfflineFixtureProcess $run $compiler ($flags + @('-main:EtgMultiplayer.SteamPair.PairTests',
            ('-out:' + $exe)) + $common + @($source) + $pairSources) ($label + '-compile')
        if ($compile.ExitCode -ne 0) { throw $compile.Text }
        $check = Invoke-OfflineFixtureProcess $run $exe @() $label
        if ($label -eq 'candidate') {
            if ($check.ExitCode -ne 0) { throw $check.Text }
        } else {
            $failed = @($check.Text -split '\r?\n' | Where-Object { $_ -like 'FAIL *' })
            $expected = if ($label -eq 'host-cutoff-control') { 1 } else { 4 }
            if ($check.ExitCode -ne 1 -or $failed.Count -ne $expected -or
                @($failed | Where-Object { $_ -notlike 'FAIL drain-target-*' }).Count) { throw $check.Text }
        }
    }
    $harness = @('Contracts.cs', 'FakeNativeBridge.cs', 'TestSupport.cs', 'FixtureTests.cs', 'CandidateTests.cs',
        'AdapterTests.cs', 'ReviewFixTests.cs', 'FakeBridgeExports.cs') |
        ForEach-Object { Join-Path $PSScriptRoot ('steam-sockets/' + $_) }
    $exe = Join-Path $run.Scratch 'adapter-regressions.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler ($flags + @('-main:EtgMultiplayer.SteamSocketsTests.HarnessProgram',
        ('-out:' + $exe)) + $common + @($adapter) + $harness) 'adapter-compile'
    if ($compile.ExitCode -ne 0) { throw $compile.Text }
    foreach ($case in @('A47', 'A48', 'A66')) {
        $check = Invoke-OfflineFixtureProcess $run $exe @('Adapter', $run.Output, 'unused', $case) $case
        Move-Item -LiteralPath (Join-Path $run.Output 'results.json') -Destination (Join-Path $run.Output ($case + '.json'))
        if ($check.ExitCode -ne 0) { throw $check.Text }
    }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.status = 'failed'
    $result.error = $_.Exception.Message
} finally {
    try {
        Remove-OfflineFixtureScratch $run
        $result.cleanup = 'passed'
    } catch {
        $result.cleanup = 'blocked'
        $result.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { throw $failure }
Write-Output 'STEAM_EVIDENCE_MANAGED passed'
