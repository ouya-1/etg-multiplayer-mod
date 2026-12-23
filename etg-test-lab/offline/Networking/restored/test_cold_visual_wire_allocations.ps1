#requires -Version 7.0
param([string]$OutputDirectory, [string]$BaselineRevision = '1c40238f')
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
. (Join-Path $PSScriptRoot '../../../support/steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-cold-visual-wire-'
$result = [ordered]@{ status = 'incomplete'; baseline = $BaselineRevision; native = $false; runs = $run.Runs }
$product = @('EtgMultiplayerDaggerReticleWire.cs', 'EtgMultiplayerBashelliskDeathWire.cs',
    'EtgMultiplayerBeholsterChargeWire.cs', 'EtgMultiplayerBossChildrenWire.cs', 'EtgMultiplayerBossActorVisualWire.cs',
    'BlackHolePresentationWire.cs', 'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs')
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $fixture = Join-Path $PSScriptRoot '../../../support/restored-companions/ColdVisualWireAllocationTests.cs'
    $corpus = Join-Path $run.Scratch 'baseline-packets.bin'
    foreach ($variant in 'baseline', 'candidate') {
        $files = foreach ($name in $product) {
            if ($variant -eq 'candidate') { Join-Path $project "src/Networking/$name"; continue }
            $lines = & git -C $project show "${BaselineRevision}:src/$name"
            if ($LASTEXITCODE) { throw "Cannot read $BaselineRevision $name" }
            $path = Join-Path $run.Scratch $name
            [IO.File]::WriteAllText($path, ($lines -join "`n"))
            $path
        }
        $exe = Join-Path $run.Scratch "$variant.exe"
        $compile = Invoke-OfflineFixtureProcess $run $compiler (@('/nologo','/langversion:5','/codepage:65001','/utf8output',
            '/optimize+',"/out:$exe",$fixture) + $files) "$variant-compile"
        if ($compile.ExitCode) { throw $compile.Text }
        $test = Invoke-OfflineFixtureProcess $run $exe @($variant, $corpus) "$variant-test"
        Write-Output $test.Text
        if ($test.ExitCode -or $test.Text -notmatch 'COLD_VISUAL_WIRE checks=\d+ failures=0') { throw "$variant regression" }
    }
    $control = Invoke-OfflineFixtureProcess $run (Join-Path $run.Scratch 'baseline.exe') @('candidate', $corpus) 'legacy-negative'
    $failures = @($control.Text -split '\r?\n' | Where-Object { $_ -like 'FAIL *' })
    if ($control.ExitCode -ne 1 -or $failures.Count -ne 10 -or @($failures | Where-Object { $_ -notmatch '^FAIL alloc (dagger|charge|death)-' }).Count) {
        throw "Expected 10 allocation-only rejections from the baseline: $($control.Text)"
    }
    $result.status = 'passed-offline'
    Write-Output 'Baseline correctly fails all 10 changed positive allocation checks.'
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'removed-scratch' }
    catch { $result.cleanup = "retained: $($_.Exception.Message)" }
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
