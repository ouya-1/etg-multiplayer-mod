#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$SourceRoot = (Split-Path $PSScriptRoot -Parent),
    [string]$ParserDirectory = ''
)
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath($SourceRoot)
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Output must be a fresh build child.'
}
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $Out

$source = Join-Path $project 'src/EtgMultiplayerProjectiles.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileSmoothLowBwTests.cs'
$fullSources = @(
    (Join-Path $project 'src/EtgMultiplayerProjectileMotion.cs'),
    (Join-Path $project 'src/EtgMultiplayerProjectileWire.cs')
)
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$parser = if ($ParserDirectory) { [IO.Path]::GetFullPath($ParserDirectory) } else { Join-Path $project 'tools/sync_audit/bin/Debug/net8.0' }
$parsers = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') | ForEach-Object { Join-Path $parser $_ }

$result = [ordered]@{
    status = 'INCOMPLETE'; checks = 0; failures = @(); metrics = @(); perf = @(); summary = @()
    compilerExit = $null; testExit = $null
}
try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    $text = [IO.File]::ReadAllText($source)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $names = @(
        'NetworkProjectile', 'RemoteProjectileCollision', 'RemoteProjectileExplosion',
        'MsgProjectileSnapshot', 'ProjectileHeaderSize', 'ProjectileSourceOffset', 'ProjectileRecordSize',
        'MaxProjectileSnapshotRecords', 'ProjectileSnapshotInterval', 'HostProjectileDriftUnits',
        'PendingProjectileExpirySeconds', 'RemoteProjectileExpirySeconds', 'RemoteProjectileExtrapolationLimit',
        'TrapOwnerFamily',
        'hostProjectiles', 'remoteProjectiles', 'hostProjectileIds', 'remoteProjectileIds', 'pendingProjectiles',
        'removedProjectileIds', 'scratchRemovedProjectiles', 'scratchLiveProjectiles', 'projectileSendTimer',
        'projectileSequence', 'projectileSnapshotsReceived', 'projectileSourceOffset', 'projectileSnapshotShapeRejected',
        'HostProjectileNeedsSend', 'MarkHostProjectileSent', 'ReadHostProjectile', 'TickProjectileSync',
        'HandleProjectileSnapshot', 'IsProjectileSampleNewer', 'ApplyProjectileVisual', 'IsTrapOwner',
        'DestroyRemoteProjectile', 'RememberLateCreateProjectile', 'PruneLateCreateProjectiles',
        'lateCreateProjectileIds', 'lateCreateProjectileOrder', 'LateCreateProjectileCapacity',
        'LateCreateProjectileSeconds', 'projectileUnknownRemovals',
        'BroadcastProjectileChunk', 'PerfArmsProjectileChunkScratch', 'perfArmsProjectileChunks',
        'WriteProjectileRecord', 'TickRemoteProjectiles',
        'AdvanceReplicaPresentationClock', 'legacyReplicaClock', 'replicaClockLogged', 'replicaPresentationTime',
        'replicaStarveDiag', 'replicaJumpCap', 'replicaStarveActive',
        'ReplicaStarveObserve', 'visualOnlyReplicas', 'projectileLateCreateRecovered',
        'scratchPendingProjectileIds', 'scratchExpiredProjectileIds',
        'scratchRemoteProjectileStates', 'remoteProjectileTickActive',
        'pendingProjectileOrder', 'ComparePendingProjectiles'
    )
    $optional = @('projectileTrailStoppingField',
        'HostProjectileKeepaliveSeconds', 'HostProjectileMinCorrectionInterval',
        'HostProjectileDensityHighThreshold', 'HostProjectileHighDensityInterval', 'HostProjectileDensityMidThreshold',
        'HostProjectileMidDensityInterval', 'HostProjectileBaseMinInterval',
        'MaxPooledNetworkProjectiles', 'clientProjectileStatePool', 'RentClientNetworkProjectile', 'ReturnClientNetworkProjectile'
    )
    $generated = [Text.StringBuilder]::new("using System;`nusing System.Collections.Generic;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    foreach ($name in $names + $optional) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            if ($_.Parent.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { return $false }
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -eq 0 -and $name -in $optional) { continue }
        if ($nodes.Count -ne 1) { throw "Expected one member: $name (found $($nodes.Count))" }
        $node = $nodes[0]
        $null = $generated.Append($text.Substring($node.Span.Start, $node.Span.Length)).Append("`n")
    }
    $null = $generated.Append("} }`n")
    $generatedPath = Join-Path $Out 'ProjectileSmoothMembers.cs'
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))

    $exe = Join-Path $Out 'projectile-smooth-low-bw.exe'
    & $csc /nologo /utf8output /warn:0 /langversion:5 /optimize+ "/out:$exe" $generatedPath $fixture @fullSources 2>&1 |
        Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) {
        Get-Content -LiteralPath (Join-Path $Out 'compile.log') | Write-Host
        throw 'ProjectileSmoothLowBwTests compilation failed.'
    }
    & $exe 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $lines = @(Get-Content -LiteralPath (Join-Path $Out 'test.log'))
    $result.checks = @($lines | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($lines | Where-Object { $_ -match '^FAIL ' })
    $result.metrics = @($lines | Where-Object { $_ -match '^METRIC ' })
    $result.perf = @($lines | Where-Object { $_ -match '^PERF ' })
    $result.summary = @($lines | Where-Object { $_ -match '^PROJECTILE_SMOOTH_LOW_BW ' })
    if ($result.testExit -ne 0 -or $result.failures.Count -gt 0 -or $result.checks -lt 7) {
        $lines | Write-Host
        throw 'ProjectileSmoothLowBwTests failed.'
    }
    $result.status = 'PASS_OFFLINE'
}
finally {
    foreach ($name in @('ProjectileSmoothMembers.cs', 'projectile-smooth-low-bw.exe')) {
        $p = Join-Path $Out $name
        if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force }
    }
    $result | ConvertTo-Json -Depth 4
}
