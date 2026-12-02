#requires -Version 7
param([string]$OutputDirectory, [string]$Baseline = '1c40238f')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-receive-pool-'
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $candidate = Join-Path $project 'src/EtgMultiplayerTransport.cs'
    $before = Join-Path $run.Scratch 'EtgMultiplayerTransport.Before.cs'
    git -C $project show "${Baseline}:src/EtgMultiplayerTransport.cs" | Set-Content -LiteralPath $before -Encoding utf8
    if ($LASTEXITCODE) { throw 'Baseline transport source unavailable' }
    $sources = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerReliableStream.cs',
        'EtgMultiplayerTransportPolicy.cs') | ForEach-Object { Join-Path "$project/src" $_ }
    $fixture = Join-Path $PSScriptRoot 'ReceivePoolTests.cs'
    foreach ($variant in 'baseline', 'candidate') {
        $exe = Join-Path $run.Scratch "$variant.exe"
        $transport = if ($variant -eq 'baseline') { $before } else { $candidate }
        $flags = @('-nologo', '-utf8output', '-langversion:5', '-optimize+', "-out:$exe")
        if ($variant -eq 'baseline') { $flags += '-define:BASELINE' }
        $compile = Invoke-OfflineFixtureProcess $run $compiler ($flags + $sources + @($transport, $fixture)) "$variant-compile"
        if ($compile.ExitCode) { throw $compile.Text }
        $result = Invoke-OfflineFixtureProcess $run $exe @() $variant
        $result.Text
        if ($result.ExitCode) { throw "$variant receive pool fixture failed" }
    }
} finally {
    Remove-OfflineFixtureScratch $run
}
