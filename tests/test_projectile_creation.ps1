#requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Out, [string]$Case = 'all', [switch]$ExpectFailure,
    [ValidateSet('None', 'NoDefer', 'NoSeed', 'NoGate')][string]$Mutation = 'None')
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $Out)) { throw 'Output must be a fresh build child.' }
$ancestor = [IO.DirectoryInfo]::new($Out)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Reparse output ancestor.'
    }
    $ancestor = $ancestor.Parent
}
$source = Join-Path $project 'src/EtgMultiplayerProjectiles.cs'
# The pooling seam lives in its own product file (issue #25 / g178); its members are
# extracted with the same AST rule so the offline regression exercises the unchanged
# product bookkeeping, not a fixture copy.
$poolingSource = Join-Path $project 'src/EtgMultiplayerProjectilePooling.cs'
$presentationSource = Join-Path $project 'src/EtgMultiplayerProjectilePresentation.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileCreationTests.cs'
$fullSources = @('EtgMultiplayerProjectilePresentation.cs', 'EtgMultiplayerWorkScheduler.cs', 'EtgMultiplayerProjectileMotion.cs',
    'EtgMultiplayerProjectileDescriptorWire.cs', 'EtgMultiplayerProjectileWire.cs',
    # #248 F13 (a2)：出生组策略是 Unity-free 的纯逻辑（含 BirthGroupLedger 类型），产品文件原样编译。
    'EtgMultiplayerBirthGroupPolicy.cs') | ForEach-Object { Join-Path $project "src/$_" }
# #323 negative controls: the very same gate, with exactly one product edit removed in memory.
# The product file on disk is never touched; the AST extraction below reads the mutated text.
function Invoke-Mutation([string]$body, [string]$name) {
    switch ($name) {
        'NoDefer' {
            $from = 'Quaternion.Euler(0f, 0f, state.angle), deferredReplicaInit);'
            $to = 'Quaternion.Euler(0f, 0f, state.angle), false);'
        }
        'NoSeed' {
            $from = '                    SeedReplicaSubclassState(state, projectile, spawnPosition, liveOwner);'
            $to = '                    // #323 mutation NoSeed: the ownerless seed is removed'
        }
        'NoGate' {
            $from = '            return HasCustomStart(prefab.GetType());'
            $to = '            return false;'
        }
        default { throw "Unknown mutation: $name" }
    }
    $count = ([regex]::Matches($body, [regex]::Escape($from))).Count
    if ($count -ne 1) { throw "Mutation $name matched $count times, expected 1" }
    return $body.Replace($from, $to)
}
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$parser = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$parsers = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') |
    ForEach-Object { Join-Path $parser $_ }
$inputs = @(@($source, $poolingSource, $fixture, $PSCommandPath, $csc) + $fullSources + $parsers | ForEach-Object {
    [ordered]@{path=$_;bytes=(Get-Item -LiteralPath $_).Length;sha256=(Get-FileHash -LiteralPath $_).Hash}
})
$null = New-Item -ItemType Directory -Path $Out
$inputs | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{status='INCOMPLETE';case=$Case;expectedFailure=[bool]$ExpectFailure;mutation=$Mutation
    boundary='Complete product decoder/drain/create/destroy members and governor. Native objects, prefab resolution, reflection and monotonic clock are fixtures; model frames are not native FPS.'
    powerShell=$PSVersionTable.PSVersion.ToString();compilerExit=$null;testExit=$null;checks=0;failures=@()}
try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    $text = [IO.File]::ReadAllText($source)
    if ($Mutation -ne 'None') {
        $text = Invoke-Mutation $text $Mutation
        Write-Host ("MUTATION=" + $Mutation)
    }
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $names = @('NetworkProjectile', 'ProjectileRecordSize', 'projectileTrailStoppingField', 'TrapOwnerFamily', 'remoteProjectiles',
        'remoteProjectileIds', 'pendingProjectiles', 'removedProjectileIds', 'projectileSnapshotsReceived',
        'scratchPendingProjectileIds', 'scratchExpiredProjectileIds', 'scratchRemoteProjectileStates',
        'remoteProjectileTickActive', 'HandleProjectileSnapshot', 'IsProjectileSampleNewer',
        'TickRemoteProjectiles', 'CreateRemoteProjectile', 'DestroyRemoteProjectile',
        # #248 F13 (a2)：产品把创建路径抽成 staged 核心；既有 23 条出生断言依赖真实创建行为，必须抽取
        # （不能空桩）。birthGroupLedger/preparedProjectiles/preparedProjectileIds/birthGroupLastCreateDeferred
        # 与其计数由产品原样抽取；其余新依赖在夹具内最小桩。
        'CreateRemoteProjectileCore', 'HandleProjectileRemove', 'RemoteProjectileCollision', 'birthGroupLedger', 'preparedProjectiles', 'preparedProjectileIds',
        'birthGroupLastCreateDeferred', 'TrapBulletKindModule',
        'ApplyProjectileVisual', 'IsTrapOwner', 'ObserveRemoteProjectileAirDeath', 'ObserveRemoteProjectileDestruction', 'ObserveRemoteProjectileTileImpact',
        'ObserveRemoteProjectileEnemyImpact', 'ObserveRemoteProjectileObjectImpact', 'NoteRemoteProjectileImpact',
        'RemoveHostProjectile', 'RetireHostProjectileAfterNativeDeath',
        # #323：客机复现体延迟初始化判据（preventPooling ∨ 子类 override Start）、按 Type 缓存的
        # 反射查询与无主补种，都是真实产品成员，不桩。
        'PrefabNeedsDeferredReplicaInit', 'HasCustomStart', 'customStartTypes',
        'customStartTypeReflections', 'SeedReplicaSubclassState',
        # #266 F2a：0x31 命中矩阵在 DestroyRemoteProjectile 内调用 AbandonPreparedProjectile，
        # 必须抽真实实现（含 PreparedHideState 与恢复函数），不能空桩。
        'AbandonPreparedProjectile', 'AbandonPreparedHideState', 'RestorePreparedHideColliders',
        'RestorePreparedHideRenderers', 'PreparedHideState', 'preparedHideStates')
    $optional = @('pendingProjectileOrder', 'ComparePendingProjectiles')
    # Pulled from src/EtgMultiplayerProjectilePooling.cs: the borrow, the retired-identity
    # cleanup, the disabled-component tracking/restore and the pool return, compiled
    # unchanged beside the main members.
    $poolNames = @('pooledDisabledComponents', 'BeginDisabledComponentTracking',
        'ForgetReusedProjectileIdentity', 'RestoreReusedComponentState',
        'TryReturnProjectileToPool', 'ForgetPooledProjectileState', 'ClearPooledProjectileState')
    $spans = [Collections.Generic.List[object]]::new()
    $generated = [Text.StringBuilder]::new("using System;`nusing System.Collections.Generic;`nusing System.Reflection;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    foreach ($entry in @(@{path=$source;names=$names;optional=$optional}, @{path=$poolingSource;names=$poolNames;optional=@()}, @{path=$presentationSource;names=@();optional=@()})) {
        $entryText = if ($entry.path -eq $source) { $text } else { [IO.File]::ReadAllText($entry.path) }
        $entryName = Split-Path $entry.path -Leaf
        $entryRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($entryText).GetRoot()
        foreach ($name in $entry.names + $entry.optional) {
            $nodes = @($entryRoot.DescendantNodes() | Where-Object {
                if ($_.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { return $false }
                if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
                }
                return $_.Identifier.ValueText -ceq $name
            })
            if ($nodes.Count -eq 0 -and ($entry.optional -contains $name)) { continue }
            if ($nodes.Count -ne 1) { throw "Expected one member: $name" }
            $node = $nodes[0]
            $spans.Add([ordered]@{member=$name;file=$entryName;start=$node.Span.Start;length=$node.Span.Length
                sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
            $null = $generated.Append($entryText.Substring($node.Span.Start, $node.Span.Length)).Append("`n")
        }
    }
    $null = $generated.Append("} }`n")
    $generatedPath = Join-Path $Out 'ProjectileCreationMembers.cs'
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $exe = Join-Path $Out 'projectile-creation.exe'
    & $csc /nologo /utf8output /warn:0 /langversion:5 /optimize+ "/out:$exe" $generatedPath $fixture @fullSources 2>&1 |
        Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { throw 'Creation fixture compilation failed.' }
    & $exe $Case 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $lines = @(Get-Content -LiteralPath (Join-Path $Out 'test.log'))
    $result.checks = @($lines | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($lines | Where-Object { $_ -match '^FAIL ' })
    $result.model = @($lines | Where-Object { $_ -match '^MODEL ' })
    $result.summary = @($lines | Where-Object { $_ -match '^PROJECTILE_CREATION ' })
    foreach ($input in $inputs) {
        if ((Get-FileHash -LiteralPath $input.path).Hash -cne $input.sha256) { throw 'Input changed during test.' }
    }
    # 强制退休的两个调用点必须走同一条“先原生死亡、后 0x31”的路径。夹具只能锁住
    # helper 内部，锁不住调用点：这里直接读这两个产品文件，顺序写反即失败。
    foreach ($caller in @('EtgMultiplayerVitals.cs', 'EtgMultiplayerActiveEffects.cs')) {
        $callerText = [IO.File]::ReadAllText((Join-Path $project "src/$caller"))
        $helperCalls = ([regex]::Matches($callerText, 'RetireHostProjectileAfterNativeDeath\(id\)')).Count
        $legacyOrder = ([regex]::Matches($callerText,
            'RemoveHostProjectile\(id\);\s*?
\s*if \(projectile != null\)(\s*?
\s*)?projectile\.DieInAir')).Count
        if ($helperCalls -lt 1 -or $legacyOrder -ne 0) {
            throw "$caller must retire through RetireHostProjectileAfterNativeDeath, never retire-before-DieInAir."
        }
    }
    $result.generatedSha256 = (Get-FileHash -LiteralPath $generatedPath).Hash
    $result.executableSha256 = (Get-FileHash -LiteralPath $exe).Hash
    if ($result.checks -lt 1 -or $result.summary.Count -ne 1 -or
        $result.testExit -ne [int][bool]$ExpectFailure -or
        (($result.failures.Count -gt 0) -ne [bool]$ExpectFailure)) { throw 'Unexpected creation fixture outcome.' }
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
        if ($live.Count) { throw 'Creation fixture output is still in use.' }
        foreach ($name in @('ProjectileCreationMembers.cs', 'projectile-creation.exe')) {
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
