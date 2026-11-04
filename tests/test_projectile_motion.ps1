#requires -Version 7.0
param([Parameter(Mandatory)][string]$Out, [string]$Case = 'all', [switch]$ExpectFailure)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Output must be a fresh build child.'
}
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$ancestor = [IO.DirectoryInfo]::new($Out)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
$source = Join-Path $project 'src/EtgMultiplayerProjectiles.cs'
$policy = Join-Path $project 'src/EtgMultiplayerProjectileDescriptorWire.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileMotionTests.cs'
$fullSources = @($policy, (Join-Path $project 'src/EtgMultiplayerBirthGroupPolicy.cs'))
foreach ($name in @('EtgMultiplayerProjectileMotion.cs', 'EtgMultiplayerProjectileWire.cs')) {
    $path = Join-Path $project "src/$name"
    if (Test-Path -LiteralPath $path) { $fullSources += $path }
}
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$parser = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$parsers = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') |
    ForEach-Object { Join-Path $parser $_ }
$paths = @($source, $fixture, $PSCommandPath, $csc) + $fullSources + $parsers
$inputs = @($paths | ForEach-Object {
    [ordered]@{path=$_;bytes=(Get-Item -LiteralPath $_).Length;sha256=(Get-FileHash -LiteralPath $_).Hash}
})
$inputs | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{status='INCOMPLETE';case=$Case;expectedFailure=[bool]$ExpectFailure;checks=0;failures=@()
    boundary='Actual complete decoder/tick/writer members; native objects, physics, resource creation and reflection are fixtures.'
    powerShell=$PSVersionTable.PSVersion.ToString();compilerExit=$null;testExit=$null}
try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    $text = [IO.File]::ReadAllText($source)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $names = @('NetworkProjectile', 'MsgProjectileSnapshot', 'ProjectileHeaderSize', 'ProjectileSourceOffset', 'ProjectileRecordSize', 'MaxProjectileSnapshotRecords', 'ProjectileSnapshotInterval', 'TrapOwnerFamily',
        'hostProjectiles', 'remoteProjectiles', 'hostProjectileIds', 'remoteProjectileIds', 'pendingProjectiles',
        'removedProjectileIds', 'scratchRemovedProjectiles', 'scratchLiveProjectiles', 'projectileSendTimer',
        'projectileSequence', 'projectileSnapshotsReceived', 'projectileSourceOffset', 'projectileSnapshotShapeRejected', 'projectileTrailStoppingField', 'ReadHostProjectile', 'TickProjectileSync',
        'HandleProjectileSnapshot', 'IsProjectileSampleNewer', 'ApplyProjectileVisual', 'IsTrapOwner',
        'BroadcastProjectileChunk', 'WriteProjectileRecord', 'TickRemoteProjectiles',
        # #246 TickProjectileSync 直接调用：复制表现钟与其开关/状态（同一 Projectiles.cs 真实成员）。
        'AdvanceReplicaPresentationClock', 'legacyReplicaClock', 'replicaClockLogged', 'replicaPresentationTime',
        # TickRemoteProjectiles 真实路径的诊断/限速/visual-only 成员（Projectiles.cs 真实定义，不复制逻辑）。
        'replicaStarveDiag', 'replicaJumpCap', 'replicaStarveActive',
        'ReplicaStarveObserve', 'visualOnlyReplicas', 'projectileLateCreateRecovered')
    # TickRemoteProjectiles 只做收端 TTL/星饥饿诊断，本夹具不调用；从 optional 摘除避免把
    # late-create/replica 诊断依赖链整体拖进生成文件（主路径仍由 TickProjectileSync/HandleProjectileSnapshot 覆盖）。
    $optional = @('scratchPendingProjectileIds', 'scratchExpiredProjectileIds',
        'scratchRemoteProjectileStates', 'remoteProjectileTickActive',
        'pendingProjectileOrder', 'ComparePendingProjectiles')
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
    foreach ($input in $inputs) {
        if ((Get-FileHash -LiteralPath $input.path).Hash -cne $input.sha256) { throw 'Input changed during test.' }
    }
    $result.generatedSha256 = (Get-FileHash -LiteralPath $generatedPath).Hash
    $result.executableSha256 = (Get-FileHash -LiteralPath $exe).Hash
    if ($result.checks -lt 1 -or $result.summary.Count -ne 1 -or $result.testExit -ne [int][bool]$ExpectFailure -or
        (($result.failures.Count -gt 0) -ne [bool]$ExpectFailure)) { throw 'Unexpected motion fixture outcome.' }
    $result.status = if ($result.testExit -eq 0) { 'PASS_OFFLINE' } else { 'FAIL_PRODUCT_PATH' }
}
catch { $result.status='FAIL_EXECUTION_OR_VALIDATION'; $result.error=$_.Exception.Message; throw }
finally {
    $cleanup = [ordered]@{status='NOT_ATTEMPTED';beforeBytes=0L;afterBytes=0L;removed=@()}
    try {
        $ancestor = Get-Item -LiteralPath $Out
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
            $ancestor = $ancestor.Parent
        }
        $cleanup.beforeBytes = [long]((Get-ChildItem -LiteralPath $Out -File | Measure-Object Length -Sum).Sum)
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
            $row = [ordered]@{name=$name;bytes=$file.Length;sha256=(Get-FileHash -LiteralPath $path).Hash}
            Remove-Item -LiteralPath $path -ErrorAction Stop
            $cleanup.removed += $row
        }
        $cleanup.status = 'CLEANED'
    } catch { $cleanup.status='BLOCKED'; $cleanup.error=$_.Exception.Message }
    $cleanup.afterBytes = [long]((Get-ChildItem -LiteralPath $Out -File | Measure-Object Length -Sum).Sum)
    $cleanup.retained = 'Input identities, extraction spans and bounded logs; byte totals exclude this result receipt.'
    $result.cleanup = $cleanup
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 6
}
