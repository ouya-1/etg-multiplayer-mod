param([switch]$BaselineOnly)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\player-shot-allocations-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$fullSources = @('tests/PlayerShotAllocationTests.cs','tests/PlayerShotLegacyLeaseFixture.cs',
    'src/EtgMultiplayerPlayerShotLease.cs','src/EtgMultiplayerProtocol.cs','src/EtgMultiplayerReliableStream.cs',
    'src/EtgMultiplayerProjectileWire.cs','src/EtgMultiplayerAllocA1Pilot.cs',
    'src/EtgMultiplayerProjectileMotion.cs','src/EtgMultiplayerCompatShotShellWire.cs',
    'src/EtgMultiplayerReplaySpriteMesh.cs') | ForEach-Object { Join-Path $project $_ }
foreach ($name in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$name.dll")
}
$members = [ordered]@{
    PlayerShots = @('HandlePlayerShots','ValidatePlayerShotFrames','ReadPlayerShotFrame','PlayerShotKey',
        'HandlePlayerShotEnds','DestroyTeammateShot','AcquireTeammateShot','ResetTeammateShot','ReleaseTeammateShotToPool',
        'TeammateShotPoolCapacity','teammateShotPool','teammateShotPoolHits','PlayerShot','PlayerShotTerminalReplay',
        'playerShotSourceOffset','UpdateTeammateShotModel','PlayerShotModel','LinearShotModel','PlayerShotVelocityChanged',
        'PlayerShotModelMaxBounceReanchors','PlayerShotModelMinBounceReanchorInterval',
        'PlayerShotModelVelocityAbsolute','PlayerShotModelVelocityFraction')
    Weapons = @('NoRemoteGun','FromWireGunId')
    RocketSync = @('ReleaseTeammateShotVisual','teammateShotVisualPool','TeammateShotVisualPoolCapacity')
}
$projection = foreach ($file in $members.Keys) {
    $source = [IO.File]::ReadAllText((Join-Path $project "src/EtgMultiplayer$file.cs"))
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
    foreach ($name in $members[$file]) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            if ($_.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { return $false }
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one product member: ${file}:$name" }
        $node = $nodes[0]
        $text = $source.Substring($node.Span.Start, $node.Span.Length)
        if ($name -ceq 'PlayerShot') {
            $text = $text.Insert($node.OpenBraceToken.Span.End - $node.Span.Start,
                "`npublic static int constructions;`npublic PlayerShot() { constructions++; }")
        }
        $text
    }
}
$baseline = "using System; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($projection -join "`n") + "`n} }"
function Compile-Run([string]$Name, [string]$Text) {
    $cs = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($cs, $Text)
    $compilerOutput = @(& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" `
        -nologo -utf8output -langversion:5 "-out:$exe" $cs @fullSources 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed, not a caught mutation: $Name`n$($compilerOutput -join "`n")" }
    $console = [Console]::Out
    $capture = [IO.StringWriter]::new()
    $sourceClockMode = $env:ETGM_SOURCE_CLOCK_LEGACY
    $modelMode = $env:ETGM_PLAYER_SHOT_MODEL
    try {
        $env:ETGM_SOURCE_CLOCK_LEGACY = '0'
        $env:ETGM_PLAYER_SHOT_MODEL = 'hybrid'
        [Console]::SetOut($capture)
        $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
        $exit = $assembly.EntryPoint.Invoke($null, $null)
    } finally {
        [Console]::SetOut($console)
        $env:ETGM_SOURCE_CLOCK_LEGACY = $sourceClockMode
        $env:ETGM_PLAYER_SHOT_MODEL = $modelMode
        $capture.Dispose()
    }
    $output = $capture.ToString().TrimEnd()
    $output | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    if ($output -notmatch '(?m)^PLAYER-SHOT-ALLOCATION checks=\d+ failures=\d+\r?$') { throw "Test did not finish: $Name" }
    [pscustomobject]@{exit=$exit; output=$output}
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
    @('flags','(flags & ~allowedFlags) != 0','(flags & ~255) != 0','invalid final record rejects all flags'),
    @('scale','Mathf.Abs(scale.x) > 100f','Mathf.Abs(scale.x) > 1000f','invalid final record rejects all scale-x'),
    @('stale','sequence - shot.frame.sequence)) <= 0','sequence - shot.frame.sequence)) < 0','duplicate and stale cannot refresh lifetime'),
    @('descriptor','shot.frame.template != template','false','descriptor changes cannot mutate live shot'),
    @('ended','if (endedTeammateShots.Contains(key))','if (false)','ended shot cannot resurrect'),
    @('capacity','teammateShots.Count >= 1024','teammateShots.Count > 1024','capacity rejects only new ids'),
    @('lifetime','frame.lastPacket = receivedAt;','frame.lastPacket = 0;','sequence wrap updates values'),
    @('validation','if (!ValidatePlayerShotFrames(packet, slot)) return false;','',
        'nonfinite late record is atomic 0'),
    @('pool-retirement','ReleaseTeammateShotToPool(shot);','','retired state and frame reused with no prior lifetime'),
    @('warm-allocation','UpdateTeammateShotModel(shot, existing, mappedSource);',
        'UpdateTeammateShotModel(shot, existing, mappedSource); if (existing) GC.KeepAlive(new byte[64]);',
        'warm receive allocates zero measured bytes')
)
foreach ($m in $mutations) {
    if (-not $baseline.Contains($m[1])) { throw "Mutation target missing: $($m[0])" }
    $r = Compile-Run $m[0] $baseline.Replace($m[1], $m[2])
    if ($r.exit -ne 1 -or $r.output -notmatch ("(?m)^FAIL " + [regex]::Escape($m[3]) + '(?: |\r?$)')) {
        throw "Mutation not caught: $($m[0])"
    }
    Write-Host "MUTATION REJECTED $($m[0])"
}
$mod = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMod.cs'))
$lease = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerPlayerShotLease.cs'))
if ($mod -notmatch 'case MsgPlayerShots:\s*return IsCompletePlayerShotPacket\(data, false\);' -or
    $mod -notmatch 'case MsgPlayerShotEnds:\s*return IsCompletePlayerShotPacket\(data, true\);' -or
    -not $lease.Contains('private const int PlayerShotHeaderSize = 24;') -or
    -not $lease.Contains('if (length < 0) length = data.Length - offset;') -or
    -not $lease.Contains('length == PlayerShotHeaderSize + data[offset + 6] * (ending ? 4 : PlayerShotRecordSize)')) {
    throw 'Packet bound contract changed'
}
[ordered]@{passed=$true; nativeUnityExecution=$false; mutations=$mutations.Count; wiringChecks=1} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
