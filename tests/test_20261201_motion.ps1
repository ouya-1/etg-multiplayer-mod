#requires -Version 7.0
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh build child.'
}
for ($ancestor = [IO.DirectoryInfo]::new($Out); $null -ne $ancestor; $ancestor = $ancestor.Parent) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output ancestor.' }
}
$null = New-Item -ItemType Directory -Path $Out
$source = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerProjectiles.cs'))
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $name) }
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
$generated = [Text.StringBuilder]::new("using System;`nusing System.Collections.Generic;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
$members = @('NetworkProjectile', 'RemoteProjectileCollision', 'RemoteProjectileExplosion',
    'HostProjectileDriftUnits', 'HostProjectileKeepaliveSeconds', 'RemoteProjectileExtrapolationLimit',
    'HostProjectileNeedsSend', 'MarkHostProjectileSent', 'CommitPreparedGroupMember', 'replicaJumpCap', 'legacyReplicaClock',
    'HandleProjectileSnapshot', 'IsProjectileSampleNewer', 'ProjectileHeaderSize', 'ProjectileSourceOffset',
    'ProjectileRecordSize', 'MaxProjectileSnapshotRecords', 'MsgProjectileSnapshot',
    'ReadHostProjectile', 'WriteProjectileRecord', 'projectileTrailStoppingField', 'RemoteProjectileExpirySeconds', 'PendingProjectileExpirySeconds',
    'AdvanceReplicaPresentationClock', 'replicaPresentationTime', 'replicaClockLogged')
foreach ($name in $members) {
    $nodes = @($root.DescendantNodes() | Where-Object {
        if ($_.Parent.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { return $false }
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        }
        return $_.Identifier.ValueText -ceq $name
    })
    if ($nodes.Count -ne 1) { throw "Expected one production member: $name" }
    $null = $generated.Append($nodes[0].ToString()).Append("`n")
}
foreach ($group in @(
    @{ file = 'EtgMultiplayerPlayerShots.cs'; names = @('HandlePlayerShots', 'ReadPlayerShotFrame', 'ValidatePlayerShotFrames',
        'PlayerShotKey', 'PlayerShotRecordSize', 'PlayerShotTerminalReplay', 'MsgPlayerShots', 'MsgPlayerShotEnds',
        'PlayerShotModel', 'LinearShotModel', 'PlayerShotModelExtrapolationLimit', 'BuildPlayerShotPacket',
        'PlayerShotSendDecision', 'PlayerShotReplayWindow') },
    @{ file = 'EtgMultiplayerPlayerShotLease.cs'; names = @('PlayerShotHeaderSize', 'PlayerShotSourceOffset', 'IsCompletePlayerShotPacket',
        'BuildPlayerShotHeader', 'BuildPlayerShotEndsPacket', 'SourceMillisNow') },
    @{ file = 'EtgMultiplayerPlayerShotProduction.cs'; names = @('EndPlayerShotProduction', 'BuildPlayerShotProductionBatch') }
)) {
    $additional = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $project ('src/' + $group.file)))).GetRoot()
    foreach ($name in $group.names) {
        $nodes = @($additional.DescendantNodes() | Where-Object {
            if ($_.Parent.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { return $false }
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one production member: $name" }
        $null = $generated.Append($nodes[0].ToString()).Append("`n")
    }
}
$create = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'CreateRemoteProjectileCore' })[0]
$spawn = @($create.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and $_.Identifier.ValueText -eq 'spawnPosition' })[0].Parent.Parent
$next = @($spawn.Parent.Statements | Where-Object { $_.Span.Start -gt $spawn.Span.Start })[0]
$null = $generated.Append("private Vector3 SampleProductionSpawn(NetworkProjectile state) { float spawnX, spawnY, spawnZ;`n").Append($spawn.ToString()).Append("`n").Append($next.ToString()).Append("`nreturn spawnPosition; }`n")
$tick = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'TickRemoteProjectiles' })[0]
$clamp = @($tick.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq '!SourceClock.Legacy' })[0]
$advance = @($tick.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'legacyReplicaClock' })[0]
$null = $generated.Append("private static Vector2 ClampProductionTarget(NetworkProjectile state, Vector2 target, float nativeDelta) { Projectile projectile = state.projectile;`n").Append($clamp.ToString()).Append("`nreturn target; }`n")
$null = $generated.Append("private static void AdvanceProductionClock(NetworkProjectile state, float nativeDelta) {`n").Append($advance.ToString()).Append("`n}`n")
$remoteLoop = @($tick.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForEachStatementSyntax] -and $_.Expression.ToString() -eq 'scratchRemoteProjectileStates' })[0]
$null = $generated.Append("private void TickProductionRemote(List<NetworkProjectile> scratchRemoteProjectileStates) { float nativeDelta = BraveTime.DeltaTime; int starvedNow = 0; float starvedMaxAge = 0f; List<uint> expired = new List<uint>();`n").Append($remoteLoop.ToString()).Append("`nforeach (uint id in expired) remoteProjectiles.Remove(id); }`n")
$playerRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerPlayerShots.cs'))).GetRoot()
$readLocal = @($playerRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ReadLocalPlayerShot' })[0]
$velocityStatements = @($readLocal.Body.Statements | Where-Object { $_.ToString().StartsWith('shot.frame.velocity') })
if ($velocityStatements.Count -ne 2) { throw 'Expected native velocity read and wall-time conversion.' }
$null = $generated.Append('private static void ReadProductionPlayerVelocity(PlayerShot shot) { Projectile projectile = shot.frame.projectile;')
foreach ($statement in $velocityStatements) { $null = $generated.Append($statement.ToString()).Append("`n") }
$null = $generated.Append("}`n")
$tickPlayer = @($playerRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TickTeammateShot' })[0]
$playerMotion = @($tickPlayer.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq '!SourceClock.Legacy && BraveTime.DeltaTime <= 0f' })
if ($playerMotion.Count -ne 1) { throw 'Expected one teammate presentation branch.' }
$null = $generated.Append('private Vector3 SampleProductionPlayer(PlayerShot shot, tk2dSprite sprite) { float x, y, z; Vector3 displayed;').Append($playerMotion[0].ToString()).Append("`nreturn displayed; } } }`n")
$projection = Join-Path $Out 'production.cs'
[IO.File]::WriteAllText($projection, $generated.ToString())
$sources = @($projection, (Join-Path $PSScriptRoot 'fixture_20261201_motion.cs'), (Join-Path $PSScriptRoot 'cases_20261201_motion.cs'))
foreach ($name in @('ProjectileMotion', 'ProjectileWire', 'WorkScheduler', 'DrawSmoothing', 'Protocol', 'ReliableStream')) { $sources += Join-Path $project "src/EtgMultiplayer$name.cs" }
$executable = Join-Path $Out '20261201_motion.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler /nologo /noconfig /utf8output /warn:0 /langversion:5 /optimize+ /r:System.dll /r:System.Core.dll "/out:$executable" @sources 2>&1 | Tee-Object -FilePath (Join-Path $Out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw 'Motion production fixture compilation failed.' }
& $executable 2>&1 | Tee-Object -FilePath (Join-Path $Out 'test.log')
exit $LASTEXITCODE
