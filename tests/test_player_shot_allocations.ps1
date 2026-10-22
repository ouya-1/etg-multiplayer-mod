param([switch]$BaselineOnly)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\player-shot-allocations-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$files = @('src/EtgMultiplayerPlayerShots.cs','src/EtgMultiplayerMod.cs',
    'src/EtgMultiplayerPlayerShotLease.cs','src/EtgMultiplayerProtocol.cs','src/EtgMultiplayerReliableStream.cs',
    'src/EtgMultiplayerProjectileWire.cs','src/EtgMultiplayerAllocA1Pilot.cs',
    'src/EtgMultiplayerProjectileMotion.cs',
    'tests/PlayerShotLegacyLeaseFixture.cs','tests/PlayerShotAllocationTests.cs','tests/test_player_shot_allocations.ps1')
$manifest = foreach ($file in $files) {
    $target = Join-Path $run $file
    $null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
    Copy-Item -LiteralPath (Join-Path $project $file) -Destination $target
    [pscustomobject]@{path=$file; sha256=(Get-FileHash -LiteralPath $target).Hash}
}
$manifest | Export-Csv -LiteralPath (Join-Path $run 'inputs.csv') -NoTypeInformation -Encoding utf8
$source = [IO.File]::ReadAllText((Join-Path $run 'src/EtgMultiplayerPlayerShots.cs'))
$methods = [regex]::Matches($source, '(?ms)^        private (?:bool (?:HandlePlayerShots|ValidatePlayerShotFrames)|void (?:DestroyTeammateShot|UpdateTeammateShotModel)|static void ReadPlayerShotFrame)\([^)]*\).*?^        \}')
if ($methods.Count -ne 5) { throw "Unexpected method count $($methods.Count)" }
$baseline = "using System; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    (($methods | ForEach-Object Value) -join "`n") + "`n} }"
function Compile-Run([string]$Name, [string]$Text) {
    $cs = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($cs, $Text)
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" `
        $cs (Join-Path $run 'tests/PlayerShotAllocationTests.cs') (Join-Path $run 'tests/PlayerShotLegacyLeaseFixture.cs') `
        (Join-Path $run 'src/EtgMultiplayerPlayerShotLease.cs') (Join-Path $run 'src/EtgMultiplayerProtocol.cs') `
        (Join-Path $run 'src/EtgMultiplayerReliableStream.cs') (Join-Path $run 'src/EtgMultiplayerProjectileMotion.cs') `
        (Join-Path $run 'src/EtgMultiplayerProjectileWire.cs') (Join-Path $run 'src/EtgMultiplayerAllocA1Pilot.cs')
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed, not a caught mutation: $Name" }
    $output = @(& $exe)
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    if (-not ($output -match '^PLAYER-SHOT-ALLOCATION checks=')) { throw "Test did not finish: $Name" }
    [pscustomobject]@{exit=$exit; output=$output -join "`n"}
}
$result = Compile-Run 'baseline' $baseline
Write-Host $result.output
Write-Host "PLAYER-SHOT-ALLOCATION $run (offline; no Unity FPS/network/GC-stall evidence)"
if ($result.exit -ne 0) { throw 'Player-shot allocation regression failed' }
if ($BaselineOnly) { return }
$mutations = @(
    @('finite-last-field','n < 9','n < 8','nonfinite late record is atomic 8'),
    @('duplicate-ids','duplicate = true;','duplicate = false;','invalid final record rejects all duplicate'),
    @('zero-id','id == 0 || ','','invalid final record rejects all zero-id'),
    @('flags','(flags & ~15) != 0','(flags & ~255) != 0','invalid final record rejects all flags'),
    @('scale','Mathf.Abs(scale.x) > 100f','Mathf.Abs(scale.x) > 1000f','invalid final record rejects all scale-x'),
    @('stale','sequence - shot.frame.sequence)) <= 0','sequence - shot.frame.sequence)) < 0','duplicate and stale cannot refresh lifetime'),
    @('descriptor','shot.frame.template != template','false','descriptor changes cannot mutate live shot'),
    @('ended','if (endedTeammateShots.Contains(key))','if (false)','ended shot cannot resurrect'),
    @('capacity','teammateShots.Count >= 1024','teammateShots.Count > 1024','capacity rejects only new ids'),
    @('lifetime','frame.lastPacket = receivedAt;','frame.lastPacket = 0;','sequence wrap updates values'),
    @('validation','if (!ValidatePlayerShotFrames(packet, slot)) return false;','',
        'nonfinite late record is atomic 0')
)
foreach ($m in $mutations) {
    if (-not $baseline.Contains($m[1])) { throw "Mutation target missing: $($m[0])" }
    $r = Compile-Run $m[0] $baseline.Replace($m[1], $m[2])
    if ($r.exit -eq 0 -or -not $r.output.Contains("FAIL $($m[3])")) { throw "Mutation not caught: $($m[0])" }
    Write-Host "MUTATION REJECTED $($m[0])"
}
$mod = [IO.File]::ReadAllText((Join-Path $run 'src/EtgMultiplayerMod.cs'))
$lease = [IO.File]::ReadAllText((Join-Path $run 'src/EtgMultiplayerPlayerShotLease.cs'))
if ($mod -notmatch 'case MsgPlayerShots:\s*return IsCompletePlayerShotPacket\(data, false\);' -or
    $mod -notmatch 'case MsgPlayerShotEnds:\s*return IsCompletePlayerShotPacket\(data, true\);' -or
    -not $lease.Contains('private const int PlayerShotHeaderSize = 24;') -or
    -not $lease.Contains('data.Length == PlayerShotHeaderSize + data[6] * (ending ? 4 : PlayerShotRecordSize)')) {
    throw 'Packet bound contract changed'
}
[ordered]@{passed=$true; nativeUnityExecution=$false; mutations=$mutations.Count; wiringChecks=1} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
