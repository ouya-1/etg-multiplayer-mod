#requires -Version 7.0
param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-boss-children-2097-'
$baseline = 'db9d91da'
$result = [ordered]@{ status = 'failed'; baseline = $baseline; native = $false; metrics = [ordered]@{} }
$childSource = 'EtgMultiplayerBossChildren.cs'
$wire = 'EtgMultiplayerBossChildrenWire.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$product = Join-Path $root 'src'
$fixture = Join-Path $PSScriptRoot 'BossChildrenReplay2097Tests.cs'
$corpus = Join-Path $run.Scratch 'reference.bin'
try {
    foreach ($name in @($childSource, $wire)) {
        $lines = git -C $root show "${baseline}:src/$name"
        if ($LASTEXITCODE) { throw "Missing baseline: $name" }
        [IO.File]::WriteAllText((Join-Path $run.Scratch $name), ($lines -join "`n"))
    }
    foreach ($mode in 'baseline','candidate') {
        $source = if ($mode -eq 'baseline') { $run.Scratch } else { $product }
        $projection = Join-Path $run.Scratch "$mode.cs"
        $members = @('BossChildView', 'BossChildren', 'BossChildrenFrame', 'BossChildrenRetirement', 'bossChildren',
            'bossChildrenFrames', 'bossChildrenRetirements', 'bossChildrenSequence', 'BroadcastBossChildren',
            'BroadcastBossChildrenFrame', 'HandleBossChildren')
        if ($mode -eq 'baseline') {
            $members += 'WriteBossChildMaterial', 'WriteBossChildOverrideColor'
            $countAt = 'byte[] packet = new byte[length];'
        } else {
            $members += 'BossChildrenRepeatSeconds', 'BossChildSample', 'bossChildrenSampleScratch',
                'bossChildrenEncodeScratch', 'SampleBossChildMaterial', 'SampleBossChildOverrideColor', 'SameBossChildColor',
                'WriteBossChildColor', 'WriteBossChildMaterial', 'NextBossChildrenSequence', 'EncodeBossChildren'
            $countAt = 'Array.Clear(packet, 0, length);'
        }
        & (Join-Path $root 'tools/extract_product_members.ps1') -Source $source -Out $projection -Members @{$childSource = $members}
        $text = [IO.File]::ReadAllText($projection)
        if ([regex]::Matches($text, [regex]::Escape($countAt)).Count -ne 1) { throw "Missing encode counter anchor: $mode" }
        [IO.File]::WriteAllText($projection, $text.Replace($countAt, ('encodes++; ' + $countAt)))
        $dependencies = 'Protocol','ReliableStream','ProjectileWire','BossPresentationLifetime' | ForEach-Object {
            Join-Path $product "EtgMultiplayer$_.cs"
        }
        $exe = Join-Path $run.Scratch "$mode.exe"
        $compiled = Invoke-OfflineFixtureProcess $run $compiler (@('/nologo','/langversion:5','/optimize+','/codepage:65001',
            "/out:$exe",$projection,$fixture,(Join-Path $source $wire)) + $dependencies) "$mode-compile"
        if ($compiled.ExitCode) { throw $compiled.Text }
        $tested = Invoke-OfflineFixtureProcess $run $exe @($mode, $corpus) "$mode-test"
        Write-Output $tested.Text
        if ($tested.ExitCode -or $tested.Text -notmatch 'BOSS_CHILDREN_REPLAY_2097 PASS') { throw "$mode regression" }
        $metrics = [ordered]@{}
        foreach ($match in [regex]::Matches($tested.Text,
            'scenario=(\S+) samples=(\d+) packets=(\d+) payloadBytes=(\d+) encodes=(\d+) allocBytes=(\d+)')) {
            $metrics[$match.Groups[1].Value] = [ordered]@{ samples = [int]$match.Groups[2].Value;
                packets = [int]$match.Groups[3].Value; payloadBytes = [long]$match.Groups[4].Value;
                encodes = [int]$match.Groups[5].Value; allocBytes = [long]$match.Groups[6].Value }
        }
        if ($metrics.Count -ne 3) { throw "Expected three measured scenarios: $mode" }
        $result.metrics[$mode] = $metrics
    }
    foreach ($name in $result.metrics.baseline.Keys) {
        if ($result.metrics.candidate[$name].allocBytes -ge $result.metrics.baseline[$name].allocBytes) {
            throw "Candidate allocation did not improve: $name"
        }
    }
    $result.status = 'passed'
} finally {
    $result.runs = $run.Runs
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'scratch removed' }
    catch { $result.cleanup = $_.Exception.Message }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
    Write-Output "BOSS_CHILDREN_2097_EVIDENCE $($run.Output)"
}
