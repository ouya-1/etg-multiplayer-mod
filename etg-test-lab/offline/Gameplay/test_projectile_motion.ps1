#requires -Version 7.0
param([string]$Out, [string]$Case = 'all', [switch]$ExpectFailure,
    [string]$SourceRoot = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))), [string]$ParserDirectory = '')
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName, [switch]$Optional) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($Optional -and $hits.Count -eq 0) { return }
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$project = [IO.Path]::GetFullPath($SourceRoot)
$isolatedDefault = -not $Out -and $env:ETGM_TEST_TEMP_OUTPUT -eq '1'
if ($isolatedDefault) { $Out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-8f-output-' + [guid]::NewGuid().ToString('N')) }
if (-not $Out) { throw 'Out must be supplied unless running with isolated temporary output.' }
$Out = [IO.Path]::GetFullPath($Out)
$outRoot = if ($isolatedDefault) { ([IO.Path]::GetTempPath()).TrimEnd('\','/') } else { Join-Path $project 'build' }
if (-not $Out.StartsWith($outRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Output must be a fresh build child.'
}
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$ancestor = [IO.DirectoryInfo]::new($Out)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
$source = Resolve-EtgmSrc $project 'EtgMultiplayerProjectiles.cs'
$policy = Resolve-EtgmSrc $project 'EtgMultiplayerProjectileDescriptorWire.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileMotionTests.cs'
$fullSources = @($policy, (Resolve-EtgmSrc $project 'EtgMultiplayerBirthGroupPolicy.cs'))
foreach ($name in @('EtgMultiplayerProjectileMotion.cs', 'EtgMultiplayerProjectileWire.cs')) {
    $path = Resolve-EtgmSrc $project $name -Optional
    if ($path -and (Test-Path -LiteralPath $path)) { $fullSources += $path }
}
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$parser = if ($ParserDirectory) { [IO.Path]::GetFullPath($ParserDirectory) } elseif ($isolatedDefault) { $PSHOME } else { Join-Path $project 'tools/sync_audit/bin/Debug/net8.0' }
$parsers = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') |
    ForEach-Object { Join-Path $parser $_ }
$paths = @($source, $fixture, $PSCommandPath, $csc) + $fullSources + $parsers
$paths | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{status='INCOMPLETE';case=$Case;expectedFailure=[bool]$ExpectFailure;checks=0;failures=@()
    boundary='Actual complete decoder/tick/writer/remove members; native objects, physics, resource creation and reflection are fixtures.'
    powerShell=$PSVersionTable.PSVersion.ToString();compilerExit=$null;testExit=$null}
try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    $text = [IO.File]::ReadAllText($source)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $names = @('NetworkProjectile', 'RemoteProjectileCollision', 'MsgProjectileSnapshot', 'ProjectileHeaderSize', 'ProjectileSourceOffset', 'ProjectileRecordSize', 'MaxProjectileSnapshotRecords', 'ProjectileSnapshotInterval', 'HostProjectileDriftUnits', 'PendingProjectileExpirySeconds', 'RemoteProjectileExpirySeconds', 'RemoteProjectileExtrapolationLimit', 'TrapOwnerFamily',
        'hostProjectiles', 'remoteProjectiles', 'hostProjectileIds', 'remoteProjectileIds', 'pendingProjectiles',
        'removedProjectileIds', 'scratchRemovedProjectiles', 'scratchLiveProjectiles', 'projectileSendTimer',
        'projectileSequence', 'projectileSnapshotsReceived', 'projectileSourceOffset', 'projectileSnapshotShapeRejected', 'HostProjectileNeedsSend', 'MarkHostProjectileSent', 'ReadHostProjectile', 'TickProjectileSync',
        'HandleProjectileSnapshot', 'IsProjectileSampleNewer', 'ApplyProjectileVisual', 'IsTrapOwner',
        'cachedOnNetworkProjectileDestroyed', 'DestroyRemoteProjectile', 'RememberLateCreateProjectile', 'PruneLateCreateProjectiles',
        'lateCreateProjectileIds', 'lateCreateProjectileOrder', 'LateCreateProjectileCapacity', 'LateCreateProjectileSeconds', 'projectileUnknownRemovals',
        'BroadcastProjectileChunk', 'PerfArmsProjectileChunkScratch', 'perfArmsProjectileChunks', 'WriteProjectileRecord', 'TickRemoteProjectiles',
        # #246 TickProjectileSync 直接调用：复制表现钟与其开关/状态（同一 Projectiles.cs 真实成员）。
        'AdvanceReplicaPresentationClock', 'legacyReplicaClock', 'replicaClockLogged', 'replicaPresentationTime',
        # TickRemoteProjectiles 真实路径的诊断/限速/visual-only 成员（Projectiles.cs 真实定义，不复制逻辑）。
        'replicaStarveDiag', 'replicaJumpCap', 'replicaStarveActive',
        'ReplicaStarveObserve', 'visualOnlyReplicas', 'projectileLateCreateRecovered')
    # TickProjectileSync 调用完整 TickRemoteProjectiles：pending 创建、TTL、源/表现钟与可靠 remove 均保留产品分支。
    # 下列 scratch 容器依当前源码存在与否提取；原生资源/终点效果仅由 fixture 记录边界调用。
    $optional = @('HostProjectileKeepaliveSeconds', 'HostProjectileMinCorrectionInterval',
        'HostProjectileDensityHighThreshold', 'HostProjectileHighDensityInterval', 'HostProjectileDensityMidThreshold',
        'HostProjectileMidDensityInterval', 'HostProjectileBaseMinInterval',
        'MaxPooledNetworkProjectiles', 'clientProjectileStatePool', 'RentClientNetworkProjectile', 'ReturnClientNetworkProjectile',
        'scratchPendingProjectileIds', 'scratchExpiredProjectileIds',
        'scratchRemoteProjectileStates', 'remoteProjectileTickActive',
        'pendingProjectileOrder', 'ComparePendingProjectiles', 'projectileTrailStoppingField')
    $spans = [Collections.Generic.List[object]]::new()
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
        if ($nodes.Count -ne 1) { throw "Expected one member: $name" }
        $node = $nodes[0]
        $spans.Add([ordered]@{member=$name;start=$node.Span.Start;length=$node.Span.Length
            sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
        $null = $generated.Append($text.Substring($node.Span.Start, $node.Span.Length)).Append("`n")
    }
    $null = $generated.Append("} }`n")
    $generatedPath = Join-Path $Out 'ProjectileMotionMembers.cs'
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $exe = Join-Path $Out 'projectile-motion.exe'
    & $csc /nologo /utf8output /warn:0 /langversion:5 /optimize+ "/out:$exe" $generatedPath $fixture @fullSources 2>&1 |
        Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { throw 'Motion fixture compilation failed.' }
    & $exe $Case 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $lines = @(Get-Content -LiteralPath (Join-Path $Out 'test.log'))
    $result.checks = @($lines | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($lines | Where-Object { $_ -match '^FAIL ' })
    $result.performance = @($lines | Where-Object { $_ -match '^PERF ' })
    $result.summary = @($lines | Where-Object { $_ -match '^PROJECTILE_MOTION ' })
    if ($result.checks -lt 1 -or $result.summary.Count -ne 1 -or $result.testExit -ne [int][bool]$ExpectFailure -or
        (($result.failures.Count -gt 0) -ne [bool]$ExpectFailure)) { throw 'Unexpected motion fixture outcome.' }
    $result.status = if ($result.testExit -eq 0) { 'PASS_OFFLINE' } else { 'FAIL_PRODUCT_PATH' }
}
catch { $result.status='FAIL_EXECUTION_OR_VALIDATION'; $result.error=$_.Exception.Message; throw }
finally {
    $cleanup = [ordered]@{status='NOT_ATTEMPTED';removed=@()}
    try {
        $ancestor = Get-Item -LiteralPath $Out
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
            $ancestor = $ancestor.Parent
        }
        $live = @(Get-Process | Where-Object {
            $_.Path -and $_.Path.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
        })
        if ($live.Count) { throw 'Motion fixture output is still in use.' }
        foreach ($name in @('ProjectileMotionMembers.cs','projectile-motion.exe')) {
            $path = Join-Path $Out $name
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
            $file = Get-Item -LiteralPath $path
            if ($file.DirectoryName -ine $Out -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Unsafe generated output.'
            }
            $row = [ordered]@{name=$name}
            Remove-Item -LiteralPath $path -ErrorAction Stop
            $cleanup.removed += $row
        }
        $cleanup.status = 'CLEANED'
    } catch { $cleanup.status='BLOCKED'; $cleanup.error=$_.Exception.Message }
    $cleanup.retained = 'Input paths, extraction spans and bounded logs.'
    $result.cleanup = $cleanup
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 6
}
