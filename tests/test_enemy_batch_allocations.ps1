#requires -Version 7.0
param([string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-batch-alloc-' + [Guid]::NewGuid().ToString('N'))))
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'Output directory already exists' }
$null = New-Item -ItemType Directory -Path $out
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
function Product($name) {
    if ($mode -eq 'before') {
        $text = git -C $project show "ae84f557:src/$name"
        if ($LASTEXITCODE) { throw "Missing baseline $name" }
        return $text -join "`n"
    }
    [IO.File]::ReadAllText((Join-Path $project "src/$name"))
}
function Member($text, $name) {
    $pattern = '(?ms)^        private [^\r\n;]*?\b' + $name + '\b(?:\([^;{}]*?\))?\s*\{.*?^        \}'
    $hits = [regex]::Matches($text, $pattern)
    if ($hits.Count -ne 1) { throw "Missing or ambiguous $name" }
    $hits[0].Value
}
$baseline = @{}
foreach ($mode in 'before','after') {
    $boss = Product 'EtgMultiplayerBosses.cs'
    $shard = Product 'EtgMultiplayerEnemyShardFx.cs'
    $parts = @(Member $boss 'BossFrame'; Member $shard 'EnemyShardBurstRecord'; Member $shard 'BuildEnemyShardBurstPacket';
        Member (Product 'EtgMultiplayerWorld.cs') 'BuildEnemyDeathPacket';
        Member (Product 'EtgMultiplayerEnemyForm.cs') 'FlushEnemyForm'; Member (Product 'EtgMultiplayerEnemyDeathDrop.cs') 'FlushDeathDropBatch')
    foreach ($name in 'BossRecordSize','BossPacketFlagHostManualCamera','MsgBossState','MsgEnemyShardBurst','EnemyShardBurstRecordSize','EnemyShardBurstHeaderSize','EnemyShardBurstMaxRecords') {
        $match = [regex]::Match(($boss + $shard), '(?m)^        private const \w+ ' + $name + '\s*=[^;]+;')
        if (!$match.Success) { throw "Missing $name" }
        $parts += $match.Value
    }
    $parts += [regex]::Matches($boss, '(?m)^        private const byte BossPacketFlagHost(?!ManualCamera)\w+ = [^;]+;').Value
    if ($boss.Contains('private bool SendHostBossState(')) {
        $parts += Member $boss 'SendHostBossState'
        $parts += 'private void SendBoss(List<BossFrame> frames) { SendHostBossState(frames, false); }'
    } else {
        $send = Member $boss 'BroadcastBossState'
        $start = $send.IndexOf('byte[] packet = new byte[12 + frames.Count * BossRecordSize];')
        $parts += 'private void SendBoss(List<BossFrame> frames) { bool anyHostSpotlight = false;' + $send.Substring($start)
    }
    $slice = Join-Path $out "$mode.cs"
    [IO.File]::WriteAllText($slice, 'using System; using System.Collections.Generic; namespace EtgMultiplayer { internal partial class EtgMultiplayerPlugin {' + ($parts -join "`n") + '}}')
    $sources = @($slice, (Join-Path $PSScriptRoot 'EnemyBatchAllocationTests.cs'))
    foreach ($name in 'EtgMultiplayerEnemyFormWire.cs','EtgMultiplayerEnemyDeathDropWire.cs','EtgMultiplayerDeathStreamWire.cs','EtgMultiplayerProjectileWire.cs') {
        $path = Join-Path $out "$mode-$name"
        [IO.File]::WriteAllText($path, (Product $name)); $sources += $path
    }
    $exe = Join-Path $out "$mode.exe"
    & $compiler -nologo -optimize+ -nowarn:0649 -langversion:5 "-out:$exe" @sources
    if ($LASTEXITCODE) { throw "$mode compile failed" }
    $lines = @(& $exe)
    if ($LASTEXITCODE) { throw "$mode checks failed" }
    $lines | Set-Content -LiteralPath (Join-Path $out "$mode.log")
    foreach ($line in $lines) {
        if ($line -notmatch '^ALLOC (\w+) (\d+)$') { throw $line }
        $channel = $Matches[1]; $bytes = [long]$Matches[2]
        if ($mode -eq 'before') { $baseline[$channel] = $bytes }
        elseif ($bytes -ge $baseline[$channel]) { throw "Allocation regression $channel $bytes" }
        Write-Output "$mode $channel $bytes B/batch"
    }
}
