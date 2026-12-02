#requires -Version 7.0
param([Parameter(Mandatory)][string]$Out, [string]$SourceDirectory = (Join-Path $PSScriptRoot '../src'))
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
$source = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerProjectiles.cs'))
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $name) }
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
$generated = [Text.StringBuilder]::new("using System;`nusing System.Collections.Generic;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
$members = @('NetworkProjectile', 'RemoteProjectileCollision', 'RemoteProjectileExplosion',
    'HostProjectileDriftUnits', 'HostProjectileKeepaliveSeconds', 'RemoteProjectileExtrapolationLimit',
    'HostProjectileMinCorrectionInterval', 'HostProjectileDensityHighThreshold', 'HostProjectileHighDensityInterval',
    'HostProjectileDensityMidThreshold', 'HostProjectileMidDensityInterval', 'HostProjectileBaseMinInterval',
    'HostProjectileNeedsSend', 'MarkHostProjectileSent', 'CommitPreparedGroupMember', 'replicaJumpCap', 'legacyReplicaClock',
    'HandleProjectileSnapshot', 'IsProjectileSampleNewer', 'ProjectileHeaderSize', 'ProjectileSourceOffset',
    'ProjectileRecordSize', 'MaxProjectileSnapshotRecords', 'MsgProjectileSnapshot',
    'ReadHostProjectile', 'WriteProjectileRecord', 'projectileTrailStoppingField', 'RemoteProjectileExpirySeconds', 'PendingProjectileExpirySeconds',
    'AdvanceReplicaPresentationClock', 'replicaPresentationTime', 'replicaClockLogged', 'InitialRemoteProjectileVelocity')
foreach ($name in $members) {
    $nodes = @($root.DescendantNodes() | Where-Object {
        if ($_.Parent.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { return $false }
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        }
        return $_.Identifier.ValueText -ceq $name
    })
    if ($nodes.Count -eq 0 -and $name -eq 'projectileTrailStoppingField') { continue }
    if ($nodes.Count -ne 1) { throw "Expected one production member: $name" }
    $null = $generated.Append($nodes[0].ToString()).Append("`n")
}
foreach ($group in @(
    @{ file = 'EtgMultiplayerPlayerShots.cs'; names = @('HandlePlayerShots', 'ReadPlayerShotFrame', 'ValidatePlayerShotFrames',
        'PlayerShotKey', 'PlayerShotRecordSize', 'PlayerShotTerminalReplay', 'MsgPlayerShots', 'MsgPlayerShotEnds',
        'PlayerShotModel', 'LinearShotModel', 'PlayerShotModelExtrapolationLimit', 'BuildPlayerShotPacket',
        'PlayerShotSendDecision', 'PlayerShotReplayWindow', 'PlayerShotVelocityChanged',
        'PlayerShotModelVelocityAbsolute', 'PlayerShotModelVelocityFraction', 'PlayerShotModelMaxBounceReanchors',
        'PlayerShotModelMinBounceReanchorInterval') },
    @{ file = 'EtgMultiplayerPlayerShotLease.cs'; names = @('PlayerShotHeaderSize', 'PlayerShotSourceOffset', 'IsCompletePlayerShotPacket',
        'BuildPlayerShotHeader', 'BuildPlayerShotEndsPacket', 'SourceMillisNow') },
    @{ file = 'EtgMultiplayerPlayerShotProduction.cs'; names = @('EndPlayerShotProduction', 'BuildPlayerShotProductionBatch') }
)) {
    $additional = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $SourceDirectory $group.file))).GetRoot()
    if ($group.file -eq 'EtgMultiplayerPlayerShotProduction.cs') {
        $batch = @($additional.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'BuildPlayerShotProductionBatch'
        })
        if ($batch.Count -eq 1 -and $batch[0].ParameterList.Parameters.Count -eq 4) {
            $group.names += 'playerShotEndScratch', 'playerShotLocalScratch'
            $null = $generated.AppendLine('private byte[] BuildPlayerShotProductionBatch(List<PlayerShotProductionEntry> entries, bool ending, bool acceptsShell) { return BuildPlayerShotProductionBatch(entries, ending, acceptsShell, new byte[PlayerShotHeaderSize + entries.Count * (ending ? 4 : PlayerShotRecordSize)]); }')
        }
    }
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
$initial = @($create.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains 'initialVelocity' })
if ($initial.Count -ne 1) { throw 'Expected one production initial velocity declaration.' }
$nativeVelocity = @($create.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains 'nativeVelocity' })
if ($nativeVelocity.Count -ne 1) { throw 'Expected one production native velocity declaration.' }
$null = $generated.Append('private void InitializeProductionSpawn(NetworkProjectile state, bool staged = false) { Vector3 spawnPosition = SampleProductionSpawn(state); Projectile projectile = state.projectile; projectile.transform.position = spawnPosition;').Append($nativeVelocity[0].ToString()).Append("`n").Append($initial[0].ToString()).Append("`n")
foreach ($assignment in @('state.clientSmoothVel', 'projectile.baseData.speed', 'projectile.specRigidbody.Velocity', 'state.committedFrame')) {
    $statements = @($create.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $_.Expression.Left.ToString() -ceq $assignment })
    if ($statements.Count -ne 1) { throw "Expected one creation assignment: $assignment" }
    $null = $generated.Append($statements[0].ToString()).Append("`n")
}
$null = $generated.Append("}`n")
$tick = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'TickRemoteProjectiles' })[0]
$clamp = @($tick.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq '!SourceClock.Legacy' })[0]
$advance = @($tick.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'legacyReplicaClock' })[0]
$null = $generated.Append("private static Vector2 ClampProductionTarget(NetworkProjectile state, Vector2 target, float nativeDelta) { Projectile projectile = state.projectile;`n").Append($clamp.ToString()).Append("`nreturn target; }`n")
$null = $generated.Append("private static void AdvanceProductionClock(NetworkProjectile state, float nativeDelta) {`n").Append($advance.ToString()).Append("`n}`n")
$remoteLoop = @($tick.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForEachStatementSyntax] -and $_.Expression.ToString() -eq 'scratchRemoteProjectileStates' })[0]
$null = $generated.Append("private void TickProductionRemote(List<NetworkProjectile> scratchRemoteProjectileStates) { float nativeDelta = BraveTime.DeltaTime; int starvedNow = 0; float starvedMaxAge = 0f; List<uint> expired = new List<uint>();`n").Append($remoteLoop.ToString()).Append("`nforeach (uint id in expired) remoteProjectiles.Remove(id); }`n")
$playerRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerPlayerShots.cs'))).GetRoot()
$readLocal = @($playerRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ReadLocalPlayerShot' })[0]
$velocityStatements = @($readLocal.Body.Statements | Where-Object { $_.ToString().StartsWith('shot.frame.velocity') })
if ($velocityStatements.Count -ne 2) { throw 'Expected native velocity read and wall-time conversion.' }
$null = $generated.Append('private static void ReadProductionPlayerVelocity(PlayerShot shot) { Projectile projectile = shot.frame.projectile;')
foreach ($statement in $velocityStatements) { $null = $generated.Append($statement.ToString()).Append("`n") }
$null = $generated.Append("}`n")
$producerRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerPlayerShotProduction.cs'))).GetRoot()
$decisionMethods = @($producerRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'UpdatePlayerShotModelDecision' })
if ($decisionMethods.Count -ne 1) { throw 'Expected one production player-shot model decision method.' }
$velocityBranches = @($decisionMethods[0].Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Condition.Expression.ToString() -ceq 'PlayerShotVelocityChanged' })
if ($velocityBranches.Count -ne 1) { throw 'Expected one production velocity demotion branch.' }
$null = $generated.Append('private void RunProductionVelocityDemotion(PlayerShotProductionEntry entry, float now) {')
foreach ($statement in $decisionMethods[0].Body.Statements) {
    if ($statement.Span.Start -gt $velocityBranches[0].Span.Start) { break }
    $null = $generated.Append($statement.ToString()).Append("`n")
}
$null = $generated.Append("}`n")
$tickPlayer = @($playerRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TickTeammateShot' })[0]
$playerMotion = @($tickPlayer.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq '!SourceClock.Legacy && BraveTime.DeltaTime <= 0f' })
if ($playerMotion.Count -ne 1) { throw 'Expected one teammate presentation branch.' }
$null = $generated.Append('private Vector3 SampleProductionPlayer(PlayerShot shot, tk2dSprite sprite) { float x, y, z; Vector3 displayed;').Append($playerMotion[0].ToString()).Append("`nreturn displayed; } } }`n")
$projection = Join-Path $Out 'production.cs'
[IO.File]::WriteAllText($projection, $generated.ToString())
$sources = @($projection, (Join-Path $PSScriptRoot 'fixture_20261201_motion.cs'), (Join-Path $PSScriptRoot 'cases_20261201_motion.cs'))
foreach ($name in @('ProjectileMotion', 'ProjectileWire', 'WorkScheduler', 'DrawSmoothing', 'Protocol', 'ReliableStream')) { $sources += Join-Path $SourceDirectory "EtgMultiplayer$name.cs" }
$executable = Join-Path $Out '20261201_motion.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler /nologo /noconfig /utf8output /warn:0 /langversion:5 /optimize+ /r:System.dll /r:System.Core.dll "/out:$executable" @sources 2>&1 | Tee-Object -FilePath (Join-Path $Out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw 'Motion production fixture compilation failed.' }
& $executable 2>&1 | Tee-Object -FilePath (Join-Path $Out 'test.log')
exit $LASTEXITCODE
