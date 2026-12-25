#requires -Version 7.0
param([string]$Out, [string]$Case = 'all', [switch]$ExpectFailure,
    [string]$SourceRoot = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))), [string]$ParserDirectory = '')
$ErrorActionPreference = 'Stop'

$project = [IO.Path]::GetFullPath($SourceRoot)
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\','/')
if (-not $Out -and $env:ETGM_TEST_TEMP_OUTPUT -eq '1') { $Out = Join-Path $temp ('etgm-motion-' + [guid]::NewGuid().ToString('N')) }
if (-not $Out) { throw 'Out must be supplied unless running with isolated temporary output.' }
$Out = [IO.Path]::GetFullPath($Out)
$isolated = $env:ETGM_TEST_TEMP_OUTPUT -eq '1'
$validOutput = if ($isolated) {
    [IO.Path]::GetDirectoryName($Out) -ieq $temp -and -not $Out.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)
} else {
    $Out.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase)
}
if (-not $validOutput) {
    throw 'Output must be a fresh build child or a direct TEMP child outside the project.'
}
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$ancestor = [IO.DirectoryInfo]::new($Out)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
$fixture = Join-Path $PSScriptRoot 'ProjectileMotionTests.cs'
$units = 'ProjectileDescriptorWire','BirthGroupPolicy','ProjectileMotion','ProjectileWire','ProjectileCorrectionRules'
$parts = 'Projectiles','ProjectilesState','ProjectileCaptureLedgerCore','ProjectileSnapshotRoute','ProjectileNativeCapture',
    'ProjectileReplicaLifecycle','ProjectileTrapBridge','BeholsterCharge','BigShotgun','PlayerProjectileTargets','Protocol'
$sources = @{}
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $project 'src') -Recurse -File -Filter 'EtgMultiplayer*.cs') {
    $name = $file.BaseName.Substring('EtgMultiplayer'.Length)
    if ($name -in ($units + $parts)) { $sources.Add($name, $file.FullName) }
}
$fullSources = @($sources[$units])
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$parser = if ($ParserDirectory) { [IO.Path]::GetFullPath($ParserDirectory) } else { $PSHOME }
$parsers = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') |
    ForEach-Object { Join-Path $parser $_ }
$paths = @($fixture, $PSCommandPath, $csc) + $sources[$parts] + $fullSources + $parsers
$paths | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{status='INCOMPLETE';case=$Case;expectedFailure=[bool]$ExpectFailure;checks=0;failures=@()
    boundary='Actual complete decoder/tick/writer/remove members; native objects, physics, resource creation and reflection are fixtures.'
    powerShell=$PSVersionTable.PSVersion.ToString();compilerExit=$null;testExit=$null}
try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    foreach ($name in $parts + $units) {
        if (!$sources[$name]) { throw "Missing production source: EtgMultiplayer$name.cs" }
    }
    $spans = [Collections.Generic.List[object]]::new()
    $types = @{}
    foreach ($part in $parts) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($sources[$part]), $null, $sources[$part])
        $root = $tree.GetRoot()
        if ($root.ContainsDiagnostics) { throw "Invalid C# source: $part" }
        foreach ($type in $root.Members[0].Members) {
            $types[$type.Identifier.ValueText] += @($type)
        }
    }
    $plugin = $types.EtgMultiplayerPlugin
    function Select-Members($containers, [string[]]$names) {
        $needed = [Collections.Generic.HashSet[string]]::new($names)
        foreach ($container in $containers) {
            foreach ($node in $container.Members) {
                $name = if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    $node.Declaration.Variables[0].Identifier.ValueText
                } else { $node.Identifier.ValueText }
                if ($name -cnotin $names) { continue }
                $null = $needed.Remove($name)
                $spans.Add([ordered]@{member=$name;source=$node.SyntaxTree.FilePath;start=$node.Span.Start;length=$node.Span.Length
                    sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
                $node.ToString()
            }
        }
        if ($needed.Count) { throw "Missing production members: $($needed -join ', ')" }
    }
    $generated = @(
        'using System; using System.Collections.Generic; using UnityEngine;'
        'using Port = EtgMultiplayer.EtgMultiplayerPlugin.ProjectileLifecyclePort;'
        'using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;'
        'using ClientReflectionPredictionPhase = EtgMultiplayer.EtgMultiplayerPlugin.ClientReflectionPredictionPhase;'
        'namespace EtgMultiplayer {'
        'public static class WireProtocol {'
        Select-Members $types.WireProtocol @('Revision','Magic')
        '} internal static class ShotRecordLayout {'
        Select-Members $types.ShotRecordLayout @('BirthMemberPacket','ValidProjectileHeader','IsCompleteProjectileAt')
        '}'
        $types.ProjectileSnapshotRouter[0].ToString()
        'internal sealed class ProjectileCaptureLedgerCore {'
        Select-Members $types.ProjectileCaptureLedgerCore @('birthGroupScanCapture','BeginScan','EndScan','projectileSequence','Sequence','NextSequence',
            'projectileSnapshotShapeRejected','TombstoneSkips','LateCreateAttempts','RejectSnapshotShape','RecordTombstoneSkip','RecordLateCreateAttempt')
        '} internal sealed class EtgMultiplayerProjectilesState {'
        Select-Members $types.EtgMultiplayerProjectilesState @('captureLedger','replicaMetrics','ProjectileReplicaMetricsCore','RecordUnknownRemoval',
            'RecordLateCreateRecovery','RecordLateCreateExpiry','projectileUnknownRemovals','projectileLateCreateRecovered','hostProjectiles',
            'remoteProjectiles','remoteProjectileIds','pendingProjectiles','preparedProjectiles','removedProjectileIds','lateCreateProjectileIds',
            'lateCreateProjectileOrder','projectileChunks','packedProjectileChunks','projectileSequence','projectileSendTimer','projectileSnapshotsReceived',
            'projectileSourceOffset','birthGroupLedger','scratchRemovedProjectiles','scratchLiveProjectiles','scratchPendingProjectileIds',
            'scratchExpiredProjectileIds','scratchRemoteProjectileStates','remoteProjectileTickActive','pendingProjectileOrder','clientProjectileStatePool',
            'cachedOnNetworkProjectileDestroyed','watchedProjectiles','replicaPresentationTime','replicaClockLogged','replicaStarveActive',
            'replicaStarveSince','replicaStarveEvents','trapBulletIndexScans','pendingProjectileTemplateRetries')
        '} internal sealed partial class ProjectileReplicaLifecycle {'
        Select-Members $types.ProjectileReplicaLifecycle @('RentClientNetworkProjectile','ReturnClientNetworkProjectile','AdvanceReplicaPresentationClock',
            'ReplicaStarveObserve','ComparePendingProjectiles','TickRemoteProjectiles','ApplyProjectilePlayerCollision','ApplyProjectileVisual',
            'DestroyRemoteProjectile','PruneLateCreateProjectiles','HostLoop','LoopSpriteDirty','AcceptLoopSnapshot','ApplyLoopSprite')
        '} public partial class EtgMultiplayerPlugin : ProjectileSnapshotRouter.IRuntime {'
        Select-Members $plugin @('NetworkProjectile','ClientReflectionPredictionState','ClientReflectionPredictionPhase','RemoteProjectileCollision',
            'RemoteProjectileExplosion','EnemySendReasons','enemySendReasons','ResetEnemySendReasons','hostLoopAnimSuppressedResends','projectilesState','projectileReplicaLifecycle',
            'MsgProjectileSnapshot','ProjectileHeaderSize','ProjectileSourceOffset','ProjectileRecordSize','MaxProjectileSnapshotRecords','ProjectileSnapshotInterval',
            'HostProjectileDriftUnits','PendingProjectileExpirySeconds','RemoteProjectileExpirySeconds','RemoteProjectileExtrapolationLimit','TrapOwnerFamily',
            'HostProjectileKeepaliveSeconds','HostProjectileNeedsSend','MarkHostProjectileSent','ReadHostProjectile','TickProjectileSync','IsTrapOwner',
            'HandleProjectileSnapshot','ApplyProjectileVisual','DestroyRemoteProjectile','PruneLateCreateProjectiles','BroadcastProjectileChunk',
            'BroadcastProjectilePacket','TickRemoteProjectiles','AdvanceReplicaPresentationClock','legacyReplicaClock','replicaStarveDiag','replicaJumpCap',
            'visualOnlyReplicas','birthGroupOff','MaxPooledNetworkProjectiles','RentClientNetworkProjectile','ComparePendingProjectiles','AcceptLoopSnapshot',
            'HostLoop','LoopSpriteDirty','playerShotSourceClock','Seal','ProfileRecords','ArrivalTime','RecordAnomaly','RecordGap','RecordRelocation',
            'PruneLateCreates','IsChallengeTrap','NewRecord','AcceptSprite','TraceBirth')
        'private sealed class PlayerShotSourceClockCore {'
        Select-Members ($plugin.Members | Where-Object { $_.Identifier.ValueText -ceq 'PlayerShotSourceClockCore' }) @(
            'sourceClockNetGaps','Anomalies','Relocations','RecordGap','RecordAnomaly','RecordRelocation')
        '} internal partial struct ProjectileLifecyclePort {'
        Select-Members ($plugin.Members | Where-Object { $_.Identifier.ValueText -ceq 'ProjectileLifecyclePort' }) @(
            'owner','ProjectileLifecyclePort','State','IsClient','hosting','PendingComparison','TryEnemy','EnemyActor','missingEnemyIds','IsFinite',
            'MaxPooledNetworkProjectiles','legacyReplicaClock','PendingProjectileExpirySeconds','CorpseProjectileKind','RemoteProjectileExpirySeconds',
            'replicaStarveDiag','RemoteProjectileExtrapolationLimit','visualOnlyReplicas','replicaJumpCap','LogBoth','TickMeduziProjectileVisuals',
            'CanCreateEnemyDummies','TickBirthGroups','IsTrapOwner','SourceClockCountMode','SourceClockTraceRecord','ApplyProjectileReflectionComponents',
            'ApplyMeduziProjectileVisual','CaptureMeduziProjectileVisual','AbandonPreparedProjectile','RetireMineFlayerTrail','ForgetMeduziProjectileVisual',
            'PerfDangerTerminal','RememberClientReflectionProjection','RestoreReusedComponentState','TryReturnProjectileToPool','hostLoopAnimSuppressedResends')
        '} } }'
    ) -join "`n"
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
    $outcomes = @($lines | Where-Object { $_ -cmatch '^(PASS|FAIL) ' })
    $result.checks = $outcomes.Count
    $result.failures = @($lines | Where-Object { $_ -match '^FAIL ' })
    $result.performance = @($lines | Where-Object { $_ -match '^PERF ' })
    $result.summary = @($lines | Where-Object { $_ -match '^PROJECTILE_MOTION ' })
    if ($Case -cne 'all' -and ($outcomes.Count -ne 1 -or $outcomes[0] -cnotmatch ('^(?:PASS|FAIL) ' + [regex]::Escape($Case) + '(: |$)'))) {
        throw "Motion case did not run independently: $Case"
    }
    $summary = "PROJECTILE_MOTION checks=$($result.checks) failures=$($result.failures.Count) unity=0 case=$Case"
    if ($result.checks -lt 1 -or $result.summary.Count -ne 1 -or $result.summary[0] -cne $summary -or $result.testExit -ne [int][bool]$ExpectFailure -or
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
if ($cleanup.status -ne 'CLEANED') { throw "Motion fixture cleanup blocked: $($cleanup.error)" }
