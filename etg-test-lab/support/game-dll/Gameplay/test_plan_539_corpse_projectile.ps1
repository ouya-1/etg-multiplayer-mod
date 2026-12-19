# Offline: compile production inline/deferred hits, capture, codec, atlas lookup and destruction
# callbacks in memory. Scope: direct projected calls only, not an end-to-end Unity, motion, decoder, frame-flush, or packet-dispatch test.
[CmdletBinding()]
param([switch]$NormalSourceCompileOnly)
$ErrorActionPreference = 'Stop'
trap { [Console]::Error.WriteLine($_.Exception.Message); [Console]::Error.WriteLine($_.ScriptStackTrace); exit 1 }
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))

function Require-PlainInput539([string]$path,[switch]$Directory) {
    $absolute = [IO.Path]::GetFullPath($path)
    if ($absolute.StartsWith('\\') -or $absolute.StartsWith('//') -or
        ($IsWindows -and [IO.DriveInfo]::new([IO.Path]::GetPathRoot($absolute)).DriveType -eq [IO.DriveType]::Network)) {
        throw "Network input is not admitted: $absolute"
    }
    $ancestors = [Collections.Generic.List[string]]::new()
    for ($p = $absolute; $p; $p = Split-Path -Parent $p) { $ancestors.Add($p) }
    for ($i = $ancestors.Count-1; $i -ge 0; $i--) {
        try { $inputItem = Get-Item -LiteralPath $ancestors[$i] -Force -ErrorAction Stop }
        catch [Management.Automation.ItemNotFoundException] { throw "Missing input: $absolute" }
        if ($inputItem.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Linked input is not admitted: $($ancestors[$i])"
        }
        if ([bool]$inputItem.PSIsContainer -ne [bool]($Directory -or $i -ne 0)) {
            throw "Missing input: $absolute"
        }
    }
    $absolute
}

function Resolve-EtgmSrc([string]$fileName) {
    $src = Require-PlainInput539 (Join-Path $root 'src') -Directory
    $files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter $fileName)
    if (!$files.Count) { throw "Missing input: $(Join-Path $src $fileName)" }
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    Require-PlainInput539 $files[0].FullName
}

function Read-Repo($name) { [IO.File]::ReadAllText((Resolve-EtgmSrc $name)) }
$c = Read-Repo 'EtgMultiplayerCombat.cs'
$p = Read-Repo 'EtgMultiplayerProjectiles.cs'
$w = Read-Repo 'EtgMultiplayerProjectileWire.cs'
$snapshot = Read-Repo 'EtgMultiplayerProjectileSnapshotRoute.cs'
$targets = Read-Repo 'EtgMultiplayerPlayerProjectileTargets.cs'
$capture = Read-Repo 'EtgMultiplayerProjectileNativeCapture.cs'
$replicaLifecycle = Read-Repo 'EtgMultiplayerProjectileReplicaLifecycle.cs'
$stateSource = Read-Repo 'EtgMultiplayerProjectilesState.cs'
$trapBridge = Read-Repo 'EtgMultiplayerProjectileTrapBridge.cs'
$treeCache539=@{}
function Root539([string]$leaf) {
    if (!$treeCache539.ContainsKey($leaf)) {
        $treeCache539[$leaf]=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Repo $leaf)).GetRoot()
    }
    $treeCache539[$leaf]
}
function Tokens539($tokens) { (@($tokens | ForEach-Object Text | Where-Object { $_ -ne '' }) -join [char]31) }
function Pattern539([string]$snippet) { Tokens539 ([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens($snippet)) }
function Owners539([string]$leaf,[string]$type) {
    $wanted=$type.Split('.')
    $owners=@((Root539 $leaf).Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and $_.Name.ToString() -ceq 'EtgMultiplayer'
    } | ForEach-Object Members)
    foreach($name in $wanted) {
        $owners=@($owners | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name -and $_.Arity -eq 0
        })
        if($name -cne $wanted[-1]){$owners=@($owners | ForEach-Object Members)}
    }
    if(!$owners.Count){throw "Missing exact EtgMultiplayer.$type in $leaf"}
    $owners
}
function MemberNode539([string]$leaf,[string]$type,[string]$name,[string]$parameters='*') {
    $qualifier,$member=if($name.Contains('::')){$name -split '::',2}else{'',$name}
    $hits=@(Owners539 $leaf $type | ForEach-Object Members | Where-Object {
        ($_.Identifier.ValueText -ceq $member -or $_.Declaration.Variables.Identifier.ValueText -ccontains $member) -and
        [string]$_.ExplicitInterfaceSpecifier.Name -ceq $qualifier -and
        ($parameters -ceq '*' -or ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Arity -eq 0 -and
            (($_.ParameterList.Parameters | ForEach-Object { $_.Type.ToString() -replace '\s','' }) -join ',') -ceq $parameters))
    })
    if($hits.Count -ne 1){throw "Expected one EtgMultiplayer.$type.$name($parameters) in $leaf; found $($hits.Count)"}
    return $hits[0]
}
function Members539([string]$leaf,[string]$type,[string[]]$names) {
    foreach($name in $names){(MemberNode539 $leaf $type $name).ToString()}
}
function MemberRange539([string]$leaf,[string]$owner,[string]$first,[string]$limit) {
    $a=MemberNode539 $leaf $owner $first
    $b=MemberNode539 $leaf $owner $limit
    if($a.Parent.SpanStart -ne $b.Parent.SpanStart -or $a.SpanStart -ge $b.SpanStart){throw "Noncontiguous $owner.$first..$limit"}
    $a.Parent.Members | Where-Object {$_.SpanStart -ge $a.SpanStart -and $_.SpanStart -lt $b.SpanStart} | ForEach-Object ToString
}
function Require-Code539($node,[string[]]$patterns) {
    $tokens=[string][char]31+(Tokens539 ($node.DescendantTokens()))+[char]31
    foreach($pattern in $patterns){
        $needle=[string][char]31+(Pattern539 $pattern)+[char]31
        if(([regex]::Matches($tokens,[regex]::Escape($needle))).Count -ne 1){
            throw "Expected one executable anchor '$pattern' in $($node.Identifier.ValueText)"
        }
    }
}
function Statement539($method,[string]$pattern,$siblings=$null) {
    $needle=Pattern539 $pattern
    $pool=if($null -eq $siblings){$method.Body.DescendantNodes()}else{$siblings.Statements}
    $hits=@($pool | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StatementSyntax] -and (
            (Tokens539 ($_.DescendantTokens())) -ceq $needle -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
             ('if'+[char]31+'('+[char]31+(Tokens539 ($_.Condition.DescendantTokens()))+[char]31+')') -ceq $needle))
    })
    if($hits.Count -ne 1){throw "Expected one executable statement '$pattern' in $($method.Identifier.ValueText); found $($hits.Count)"}
    $hits[0]
}
function StatementRange539($method,[string]$first,[string]$limit) {
    $a=Statement539 $method $first;$b=Statement539 $method $limit $a.Parent
    if($a.Parent.SpanStart -ne $b.Parent.SpanStart -or $a.SpanStart -ge $b.SpanStart){throw "Statement scopes/order changed: $first .. $limit"}
    @($a.Parent.Statements | Where-Object {$_.SpanStart -ge $a.SpanStart -and $_.SpanStart -lt $b.SpanStart} | ForEach-Object ToString) -join [Environment]::NewLine
}

function Require([string]$source,$items) {
    foreach ($item in $items) { if (!$source.Contains($item)) { throw "Missing $item" } }
}
if (!$NormalSourceCompileOnly) {
    # The historical full gate needs its original native reference. No checkout
    # discovery, child Git or fallback to a different tree.
    $native = Require-PlainInput539 (Join-Path $root 'decompiled/KilledEnemiesBecomeProjectileModifier.cs')
    $n = [IO.File]::ReadAllText($native)
    Require $n @('if (CompletelyBecomeProjectile && (bool)hitRigidbody.sprite)', 'Instantiate(BaseProjectile.gameObject',
        'SetSprite(hitRigidbody.sprite.Collection, hitRigidbody.sprite.spriteId)', 'component.shouldRotate = true;',
        'GetMaxHealth() * 2f', '"Pinball"')
}
$combatLeaf='EtgMultiplayerCombat.cs'
$pluginType='EtgMultiplayerPlugin'
$projectilesLeaf='EtgMultiplayerProjectiles.cs'
$replicaLeaf='EtgMultiplayerProjectileReplicaLifecycle.cs'
$captureLeaf='EtgMultiplayerProjectileNativeCapture.cs'
$routerLeaf='EtgMultiplayerProjectileSnapshotRoute.cs'
$targetsLeaf='EtgMultiplayerPlayerProjectileTargets.cs'
$replicaType='ProjectileReplicaLifecycle'
Require-Code539 (MemberNode539 $combatLeaf $pluginType InstallCombatHooks 'Harmony') @('typeof(KilledEnemiesBecomeProjectileModifier), "HandleHitEnemy"', 'typeof(CorpseConversion), "Transpiler"')
Require-Code539 (MemberNode539 $combatLeaf $pluginType InstallNativeCombatOwnerHooks 'Harmony') @('typeof(KilledEnemiesBecomeProjectileModifier), "HandleHitEnemyHitEnemy"', 'typeof(PinballCombatOwnerPatch), "ProjectilePrefix"')
Require-Code539 (MemberNode539 $combatLeaf 'EtgMultiplayerPlugin.CorpseConversion' Transpiler 'IEnumerable<CodeInstruction>') @('instruction.opcode == OpCodes.Stfld && rotate.Equals(instruction.operand)', 'OpCodes.Ldarg_2')
Require-Code539 (MemberNode539 $combatLeaf $pluginType HandleEnemyHit 'byte[],PeerHandle,Peer') @('deferred.corpse = corpse;', 'if (corpse && applied > 0f')
Require-Code539 (MemberNode539 $combatLeaf $pluginType DrainHitRecords 'int') @('hit.corpse && applied > 0f')
Require-Code539 (MemberNode539 $combatLeaf $pluginType ConvertRemoteCorpse 'HealthHaver,float,Vector2') @('health == null || !health.IsDead', '!HasValidCorpseSpriteFrame(collection, spriteId)', 'LogBoth("ConvertRemoteCorpse failed: " + ex.Message);')
Require-Code539 (MemberNode539 $combatLeaf $pluginType FullStarModifier '') @('modifier.CompletelyBecomeProjectile', 'controller.OverrideProjectile')
Require-Code539 (MemberNode539 $projectilesLeaf $pluginType MsgProjectileSnapshot) @('MsgProjectileSnapshot = 0x30;')
Require-Code539 (MemberNode539 $projectilesLeaf $pluginType MsgProjectileRemove) @('MsgProjectileRemove = 0x31;')
Require-Code539 (MemberNode539 $projectilesLeaf $pluginType ProjectileRecordSize) @('ProjectileRecordSize = 52;')
Require-Code539 (MemberNode539 $projectilesLeaf $pluginType InstallProjectileHooks 'Harmony') @('AccessTools.Method(typeof(Projectile), "DieInAir")','AccessTools.Method(typeof(Projectile), "OnDestroy")')
Require-Code539 (MemberNode539 $targetsLeaf $pluginType HandleProjectileSnapshot 'byte[]') @('ProjectileSnapshotRouter.Receive(this, projectilesState, packet, ProjectileSourceOffset, CorpseProjectileKind);')
$routerNode539=MemberNode539 $routerLeaf ProjectileSnapshotRouter Receive 'IRuntime,EtgMultiplayerProjectilesState,byte[],int,int'
Require-Code539 $routerNode539 @('kind > 3 && !runtime.IsChallengeTrap(owner, kind) && kind != corpseKind')
Require-Code539 (MemberNode539 $captureLeaf $pluginType OnNetworkProjectileDestroyed 'Projectile') @('projectilesState.hostProjectileIds.TryGetValue(projectile, out id)) RemoveHostProjectile(id);')
Require-Code539 (MemberNode539 $captureLeaf $pluginType RegisterHostProjectile 'Projectile,int,byte,ushort,byte,byte') @('WatchProjectile(projectile);')
Require-Code539 (MemberNode539 $captureLeaf $pluginType ReadHostProjectile 'NetworkProjectile') @('state.velocity = synthesizedWallVelocity', 'projectile.baseData.damage', 'projectile.collidesWithPlayer ? 2 : 0')
Require-Code539 (MemberNode539 $replicaLeaf $replicaType DestroyRemoteProjectile 'Port,uint,bool,byte') @('port.State.removedProjectileIds.Add(id);','port.State.remoteProjectiles.Remove(id);')
Require-Code539 (MemberNode539 $replicaLeaf $replicaType CreateRemoteProjectileCore 'Port,NetworkProjectile,bool') @('bool corpse = state.kind == Port.CorpseProjectileKind;', 'corpseAtlas = port.ResolveCorpseCollection(state, owner);','projectile.sprite.SetSprite(corpseAtlas, state.spriteId);', 'projectile.collidesWithEnemies = false;','projectile.Owner = null;', 'projectile.Shooter = null;', 'liveOwner = false;', 'port.WatchProjectile(projectile);')
$prefabNode539=MemberNode539 $replicaLeaf $replicaType ResolveProjectilePrefab 'Port,NetworkProjectile,object'
Require-Code539 $prefabNode539 @('return modifier != null ? modifier.BaseProjectile : null;')
$ackNode539=MemberNode539 $combatLeaf $pluginType HandleEnemyHitAck 'byte[]'
$ack=$ackNode539.ToString()
if(@($ackNode539.Body.DescendantTokens() | Where-Object { $_.ValueText -cin @('Instantiate','OnHitEnemy','ConvertRemoteCorpse','HandleHitEnemy') }).Count){throw 'ACK replayed conversion'}
$d = Read-Repo 'EtgMultiplayerProjectileDescriptorWire.cs'
$pass=StatementRange539 (MemberNode539 $replicaLeaf $replicaType TickRemoteProjectiles 'Port') 'List<uint> queued = port.State.scratchPendingProjectileIds;' 'List<uint> expired = port.State.scratchExpiredProjectileIds;'
$prefabLimit539=Statement539 $prefabNode539 'if (Port.IsTrapOwner(state.owner) && state.kind == Port.RoomChallengeProjectileKind)'
if($prefabLimit539.Parent.SpanStart -ne $prefabNode539.Body.SpanStart){throw 'Corpse prefab boundary moved'}
$prefabHeaderSpan539=[Microsoft.CodeAnalysis.Text.TextSpan]::FromBounds($prefabNode539.SpanStart,$prefabNode539.Body.OpenBraceToken.Span.End)
$prefab=(Read-Repo $replicaLeaf).Substring($prefabHeaderSpan539.Start,$prefabHeaderSpan539.Length) + [Environment]::NewLine +
    (@($prefabNode539.Body.Statements | Where-Object {$_.SpanStart -lt $prefabLimit539.SpanStart} | ForEach-Object ToString) -join [Environment]::NewLine)
$receive=StatementRange539 $routerNode539 'NetworkProjectile state = existed ? previous : runtime.NewRecord();' 'if (!SourceClock.Legacy)'
$refresh=StatementRange539 $routerNode539 'state.lastPacket = arrivedAt;' 'if (existed && state.projectile != null)'

$pluginLeaf = 'EtgMultiplayerProjectiles.cs'
$pluginType = 'EtgMultiplayerPlugin'
$replicaLeaf = 'EtgMultiplayerProjectileReplicaLifecycle.cs'
$captureLeaf = 'EtgMultiplayerProjectileNativeCapture.cs'
$stateLeaf = 'EtgMultiplayerProjectilesState.cs'
$routerLeaf = 'EtgMultiplayerProjectileSnapshotRoute.cs'
$beholsterLeaf = 'EtgMultiplayerBeholsterCharge.cs'
$targetsLeaf = 'EtgMultiplayerPlayerProjectileTargets.cs'
$portOwner = 'EtgMultiplayerPlugin.ProjectileLifecyclePort'
$portBasics = (Members539 $beholsterLeaf $portOwner @('owner','ProjectileLifecyclePort','State')) -join [Environment]::NewLine
$routerNewRecord = Members539 $routerLeaf 'ProjectileSnapshotRouter.IRuntime' @('NewRecord')
$runtimeNewRecord = Members539 $targetsLeaf $pluginType @('ProjectileSnapshotRouter.IRuntime::NewRecord')
$stateField539 = Members539 $pluginLeaf $pluginType @('projectilesState')
$replicaField539 = Members539 $beholsterLeaf $pluginType @('projectileReplicaLifecycle')
$rentBridge539 = Members539 $beholsterLeaf $pluginType @('RentClientNetworkProjectile')
$rent539 = Members539 $replicaLeaf 'ProjectileReplicaLifecycle' @('RentClientNetworkProjectile')
$clientPool539 = Members539 $stateLeaf 'EtgMultiplayerProjectilesState' @('clientProjectileStatePool')
$returnBridge539=(MemberNode539 $beholsterLeaf $pluginType ReturnClientNetworkProjectile 'NetworkProjectile').ToString()
$return539=(MemberNode539 $replicaLeaf ProjectileReplicaLifecycle ReturnClientNetworkProjectile 'Port,NetworkProjectile').ToString()
$poolLimit539=Members539 $pluginLeaf $pluginType @('MaxPooledNetworkProjectiles')
$resetNode539=MemberNode539 $pluginLeaf 'EtgMultiplayerPlugin.NetworkProjectile' ResetForPool ''
$resetIdentity539=(Statement539 $resetNode539 'id = 0u;').ToString() + (Statement539 $resetNode539 'projectile = null;').ToString()
function Compile539([string]$source, [string]$label) {
    $opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$opts)
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -File -Filter '*.dll' |
        ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName) })
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($label,[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree),$refs,$options)
    $stream = [IO.MemoryStream]::new()
    try {
        $emitted = $comp.Emit($stream)
        if (!$emitted.Success) {
            $errors = @($emitted.Diagnostics | Where-Object Severity -eq Error)
            foreach ($diagnostic in $errors) { [Console]::Error.WriteLine($diagnostic.ToString()) }
            throw "$label C#5 diagnostics=$($errors.Count)"
        }
    } finally { $stream.Dispose() }
}
if ($NormalSourceCompileOnly) {
    # Verify the complete ordinary-source borrow binding with exact declarations.
    # The synthetic plug-in exposes only the external role predicate and DTO.
    $borrowProbe = @"
using System;
using System.Collections.Generic;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.ProjectileLifecyclePort;
using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;
namespace EtgMultiplayer {
    internal static class ProjectileSnapshotRouter {
        internal interface IRuntime { $routerNewRecord }
    }
    internal sealed class EtgMultiplayerProjectilesState { $clientPool539 }
    internal sealed class ProjectileReplicaLifecycle { $rent539 }
    internal sealed class EtgMultiplayerPlugin : ProjectileSnapshotRouter.IRuntime {
        internal sealed class NetworkProjectile {}
        private bool IsClient { get { return true; } }
        $stateField539
        $replicaField539
        $rentBridge539
        $runtimeNewRecord
        internal struct ProjectileLifecyclePort { $portBasics }
    }
}
"@
    Compile539 $borrowProbe 'CorpseProjectileBorrowBinding539'
    'PASS normal-source C#5 compile: IRuntime.NewRecord -> plug-in bridge -> lifecycle/port -> owned client pool; no assembly loaded or executed.'
    $commentOnly539=[Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration('void M() { /* Required(); */ }')
    $badAnchor539=$false
    try {Require-Code539 $commentOnly539 @('Required();')} catch {if($_.Exception.Message -like "Expected one executable anchor*"){$badAnchor539=$true}else{throw}}
    if(!$badAnchor539){throw 'Comment-only anchor survived'}
    'PASS Roslyn source-anchor negative: disabled-by-comment call rejected.'
}
$stateProjection539 = @(
    Members539 $stateLeaf 'EtgMultiplayerProjectilesState' @('hostProjectiles','hostProjectileIds','pendingProjectiles','remoteProjectiles',
        'remoteProjectileIds','removedProjectileIds','projectileChunks','packedProjectileChunks','projectileRemovePacket','projectileImpactPacket',
        'projectileExplosionPacket','nextProjectileId','pendingProjectileOrder','cachedOnNetworkProjectileDestroyed','unresolvedEnemyProjectiles',
        'corpseCollections','scratchPlainRemoveIds','plainProjectileRemovePackets')
    Members539 $stateLeaf 'EtgMultiplayerProjectilesState' @('projectileRescan','TryBeginCorpseScan')
    'sealed class ProjectileRescanCore {'
    Members539 $stateLeaf 'EtgMultiplayerProjectilesState.ProjectileRescanCore' @('nextCorpseCollectionScan')
    (MemberNode539 $stateLeaf 'EtgMultiplayerProjectilesState.ProjectileRescanCore' TryBeginCorpseScan '').ToString()
    '}'
    Members539 $stateLeaf 'EtgMultiplayerProjectilesState' @('captureLedger','watchedProjectiles','preparedProjectiles',
        'scratchPendingProjectileIds','scratchSingleHostProjectile','preparedProjectileIds','lateCreateProjectileIds','trapBulletIndexMisses',
        'pendingProjectileTemplateRetries','ProjectileReplicaMetricsCore','replicaMetrics',
        'RecordUnknownRemoval','RecordLateCreateRecovery')
    $clientPool539
) -join [Environment]::NewLine
$portRuntime539 = (Members539 $beholsterLeaf $portOwner @('PendingComparison','TryEnemy','EnemyActor','IsClient',
    'PendingProjectileExpirySeconds','CorpseProjectileKind','MaxPooledNetworkProjectiles','missingEnemyIds','ResolveCorpseCollection','IsTrapOwner',
    'MatchesCorpseSprite','TrapBulletHash','RetireMineFlayerTrail','ForgetMeduziProjectileVisual','PerfDangerTerminal',
    'RememberClientReflectionProjection','AbortClientReflectionPrediction','RestoreProjectileRange','RestoreReusedComponentState',
    'TryReturnProjectileToPool','AbandonPreparedProjectile')) -join [Environment]::NewLine
$terminalStorage539 = (Members539 $beholsterLeaf 'EtgMultiplayerPlugin.NetworkProjectile' @('loopBlocked','impactScratch','explosionScratch',
    'SetTerminalImpact','SetTerminalExplosion')) -join [Environment]::NewLine
$accessLeaf539 = 'EtgMultiplayerSessionAuthorityAccess.cs'
$heartbeatLeaf539 = 'EtgMultiplayerModNetworkHeartbeat.cs'
$worldLeaf539 = 'EtgMultiplayerWorld.cs'
$worldMember539 = Members539 $worldLeaf539 $pluginType @('IsWorldPayload')
# HitBatchEnabled asks about only these two opcodes. Project its two direct
# admission operands, not a test-only approval or the unrelated world routes.
$worldPredicate539 = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration($worldMember539)
if ($worldPredicate539.Body.Statements.Count -ne 1 -or $worldPredicate539.Body.Statements[0].Kind().ToString() -cne 'ReturnStatement') {
    throw 'World membership projection did not find a single production return'
}
$worldOperands539 = $worldPredicate539.Body.Statements[0].Expression
$hitAdmission539 = @()
while ($worldOperands539.Kind().ToString() -ceq 'LogicalOrExpression') {
    $right = $worldOperands539.Right
    if ($right.Kind().ToString() -ceq 'EqualsExpression' -and $right.Left.ToString() -ceq 'type' -and
            $right.Right.ToString() -cin @('WireProtocol.MsgEnemyHitBatch','WireProtocol.MsgEnemyHitBatchAck')) {
        $hitAdmission539 += $right.ToString()
    }
    $worldOperands539 = $worldOperands539.Left
}
if (@($hitAdmission539 | Sort-Object -Unique).Count -ne 2 -or $hitAdmission539.Count -ne 2) {
    throw 'World membership projection lost the exact hit/ACK operands'
}
$identityPort539 = (Members539 $accessLeaf539 'EtgMultiplayerPlugin.ParticipantIdentityPort' @('owner','ParticipantIdentityPort',
    'participantId','wireSessionId','localIncarnationId','connectionNonce','localOriginBinding','IsClient','originBindings')) -join [Environment]::NewLine
$identityFlow539 = (Members539 'EtgMultiplayerIdentity.cs' 'ParticipantIdentityFlow' @('LocalOriginBinding','EnsureLocalIncarnation','DeriveGuid')) -join [Environment]::NewLine
$sessionCore539 = Members539 'EtgMultiplayerSessionAuthorityCore.cs' 'SessionAuthorityCore' @('SessionStarted','Hosting','HostFloorCounter',
    'MySlot','MyFloor','SessionEpoch','sessionStarted','hosting','hostFloorCounter','mySlot','myFloor','sessionEpoch','RestoreHost',
    'PrepareJoin','AssignSlot','InstallEpoch','AcceptClientEpoch','PublishHostFloor','PublishClientFloor')
$wireState539 = Members539 'EtgMultiplayerWireSessionAdmissionIdentityCore.cs' 'WireSessionAdmissionIdentityCore' @('State')
$originTable539 = (Owners539 'EtgMultiplayerProtocol.cs' OriginBindingTable).ToString()
$peerHandle539 = (Owners539 'EtgMultiplayerTransport.cs' PeerHandle).ToString()
$fixturePeer539 = (Members539 $heartbeatLeaf539 'EtgMultiplayerPlugin.Peer' @('assignedSlot','originBinding')) -join [Environment]::NewLine
$parts = @(
    Members539 'EtgMultiplayerCombat.cs' $pluginType @('PlayerRunStats','RoomLedgerShare','CollectedHitAck','combatHitScope','applyingHitSlot',
        'HitSessionMatches','collectingHitReplies','ReplyToEnemyHit','ReplyFinalHit','FlushHitReplies','hitBatchBuffers','NewHitBatch','HitBatchEnabled')
    Members539 $accessLeaf539 $pluginType @('sessionAuthority','sessionStarted','hosting','hostFloorCounter','mySlot','myFloor','sessionEpoch',
        'participantId','localIncarnationId','connectionNonce','localOriginBinding','originBindings','wireAdmission','wireSessionId','LocalOriginBinding')
    Members539 $heartbeatLeaf539 $pluginType @('IsClient','HasManualPeer','manualPeer')
    Members539 $worldLeaf539 $pluginType @('IsWorldSessionEnvelopeReady')
    Members539 'EtgMultiplayerMod.cs' $pluginType @('PacketSize','Magic','BuildPacket','WritePacketHeader')
    "private const byte ProtocolRevision = WireProtocol.Revision;"
    "private static bool IsWorldPayload(byte type) { return $($hitAdmission539 -join ' || '); }"
    Members539 $pluginLeaf $pluginType @('MsgProjectileSnapshot','MsgProjectileRemove','ProjectileHeaderSize','ProjectileSourceOffset',
        'ProjectileRecordSize','MaxProjectileSnapshotRecords','PendingProjectileExpirySeconds','RemoteProjectileExpirySeconds','TrapOwnerFamily')
    Members539 $captureLeaf $pluginType @('CorpseCollectionKey','CaptureCorpseProjectile','DiscardCorpseProjectile','HasValidCorpseSpriteFrame',
        'MatchesCorpseSprite','CachedCorpseCollection','ResolveCorpseCollection','RegisterHostProjectile','NetworkProjectileDestroyedHandler',
        'WatchProjectile','OnWatchedProjectileDestroying','OnNetworkProjectileDestroyed','RemoveHostProjectile','ClearHostReflectionFlags',
        'UnlinkHostProjectile','FlushPlainProjectileRemoves')
    Members539 'EtgMultiplayerProjectileTrapBridge.cs' $pluginType @('IsTrapOwner')
    (MemberNode539 'EtgMultiplayerProjectileTrapBridge.cs' $pluginType TrapBulletHash 'NetworkProjectile').ToString()
    'static class WireProtocol {'
    Members539 'EtgMultiplayerProtocol.cs' 'WireProtocol' @('BasePacketSize','Magic','Revision','EnvelopeSize','DatagramBudget','MaxInnerPayload',
        'MsgEnemyHitBatch','MsgEnemyHitBatchAck')
    '} static class BirthGroupPolicy {'
    Members539 'EtgMultiplayerBirthGroupPolicy.cs' 'BirthGroupPolicy' @('MessageTypeProjectile')
    '}'
    'internal sealed class ProjectileCaptureLedgerCore {'
    Members539 'EtgMultiplayerProjectileCaptureLedgerCore.cs' 'ProjectileCaptureLedgerCore' @('plainRemoveFrame','birthGroupScanCapture',
        'birthGroupLateCaptures','projectileSequence','NeedsRemoveFlush','QueuePlainRemove','Scanning','RecordLateCapture','RecordPrepareFailure','NextSequence')
    '}'
    Members539 'EtgMultiplayerPlayerProjectileTargets.cs' $pluginType @('BroadcastProjectileChunk','BroadcastProjectilePacket','IsProjectileSampleNewer')
    'static class ProjectileSnapshotRouter {'
    "internal interface IRuntime { $routerNewRecord }"
    Members539 $routerLeaf 'ProjectileSnapshotRouter' @('ProjectileHeaderSize','ProjectileRecordSize','BuildChunk','ChunkScratch','WriteRecord','IsNewer')
    '}'
    (MemberNode539 $combatLeaf $pluginType CorpseConversion).ToString()
    (MemberNode539 $combatLeaf $pluginType ConvertRemoteCorpse 'HealthHaver,float,Vector2').ToString()
    # Run the real host queue, dedup, damage accounting and ACK paths in both modes.
    MemberRange539 $combatLeaf $pluginType MsgEnemyHit MsgRunStats
    MemberRange539 $combatLeaf $pluginType hostHitRequestsReceived runStats
    MemberRange539 $combatLeaf $pluginType enemyHitsApplied HitSessionMatches
    (MemberNode539 $combatLeaf $pluginType CaptureHitAck 'uint').ToString()
    (MemberNode539 $combatLeaf $pluginType RetireIfCurrent 'HitTicket').ToString()
    MemberRange539 $combatLeaf $pluginType CombatFloatBits PlayerRunStats
    MemberRange539 $combatLeaf $pluginType EnemyHitGlitter InstallCombatHooks
    MemberRange539 $combatLeaf $pluginType RemoteHitSource DrainDeferredHostHits
    MemberRange539 $combatLeaf $pluginType DrainHitRecords DiscardHostHitQueue
    (MemberNode539 $combatLeaf $pluginType BuildHitAck 'uint,int,float,float,byte[]').ToString()
) -join [Environment]::NewLine
$retirement539 = (Members539 $replicaLeaf 'ProjectileReplicaLifecycle' @('HandleProjectileRemove','DestroyRemoteProjectile',
    'ComparePendingProjectiles','AcceptLoopSnapshot','ApplyLoopSprite')) -join [Environment]::NewLine
$retirement539 = $retirement539.Replace('ReplayPreparedRemoteProjectileTerminal(port, id, prepared, terminalEffects)', 'port.FixtureReplayPrepared(id, prepared, terminalEffects)')
$retirement539 = $retirement539.Replace('StopRemoteProjectilePresentation(port, retired, tombstone, terminalEffects)', 'port.FixtureStopPresentation(retired, tombstone, terminalEffects)')
$retirement539 = $retirement539.Replace('ReturnClientNetworkProjectile(port, ', 'port.FixtureReturnRecord(')
$combatHitScope539 = Read-Repo 'EtgMultiplayerCombatHitScopeCore.cs'
$code = @"
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Net;
using System.Text;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.ProjectileLifecyclePort;
using Projectile = EtgMultiplayer.EtgMultiplayerPlugin.Projectile;
using tk2dSpriteCollectionData = EtgMultiplayer.EtgMultiplayerPlugin.tk2dSpriteCollectionData;
using Time = EtgMultiplayer.EtgMultiplayerPlugin.Time;
using ProjectileCaptureLedgerCore = EtgMultiplayer.EtgMultiplayerPlugin.ProjectileCaptureLedgerCore;
$($combatHitScope539.Substring($combatHitScope539.IndexOf('namespace EtgMultiplayer')))
$($w.Substring($w.IndexOf('namespace EtgMultiplayer')))
$($d.Substring($d.IndexOf('namespace EtgMultiplayer')))
namespace EtgMultiplayer {
internal sealed class SessionAuthorityCore { $($sessionCore539 -join [Environment]::NewLine) }
internal static class WireSessionAdmissionIdentityCore { $wireState539 }
internal static class ParticipantIdentityFlow { $identityFlow539 }
$originTable539
$peerHandle539
internal sealed class EtgMultiplayerProjectilesState {
    $stateProjection539
    internal readonly EtgMultiplayerPlugin.Ledger birthGroupLedger=new EtgMultiplayerPlugin.Ledger();
    internal readonly EtgMultiplayerPlugin.Ledger projectileSourceOffset=new EtgMultiplayerPlugin.Ledger();
}
public class EtgMultiplayerPlugin : EtgMultiplayerPlugin.ProjectileSnapshotRouter.IRuntime {
    public class tk2dSpriteDefinition {
        public string name = "frame";
        public bool enabled = true;
        public bool Valid { get { return name.Length != 0 && enabled; } }
    }
    public class tk2dSpriteCollectionData {
        public string name, spriteCollectionName, spriteCollectionGUID;
        public tk2dSpriteDefinition[] spriteDefinitions = {new tk2dSpriteDefinition(),new tk2dSpriteDefinition(),new tk2dSpriteDefinition()};
        public tk2dSpriteCollectionData platformInst;
        public bool forceNullInst, throwInst;
        public tk2dSpriteCollectionData inst { get {
            if (throwInst) throw new Exception("atlas");
            return forceNullInst ? null : (platformInst ?? this);
        } }
    }
    public class Sprite {
        public tk2dSpriteCollectionData Collection;
        public int writes;
        int current;
        public int spriteId {
            get { return current; }
            set { writes++; current=value; }
        }
        public void SetSprite(tk2dSpriteCollectionData atlas,int id) {
            if (fault==Fault.Sprite) throw new Exception("sprite");
            Collection=atlas; spriteId=id;
        }
    }
    public class AIActor {
        public Sprite sprite;
        public SpeculativeRigidbody specRigidbody;
        public HealthHaver healthHaver;
        public Knockback knockbackDoer;
        public bool IsNormalEnemy=true,IsGone,HasBeenGlittered,HasBeenEngaged,isActiveAndEnabled=true,StealthDeath,erased;
        public Transform transform=new Transform();
        public void EraseFromExistence() {
            StealthDeath=true;
            if (fault==Fault.Erase) throw new Exception("erase");
            erased=true;
        }
    }
    public class HealthHaver {
        public AIActor aiActor;
        public bool IsBoss;
        public float hp=5;
        public bool IsDead { get { return hp<=0; } }
        public float GetCurrentHealth(){return hp;}
    }
    public class SpeculativeRigidbody {
        public AIActor aiActor;
        public Sprite sprite;
        public bool enabled=true,CollideWithOthers=true;
        public List<PixelCollider> PixelColliders=new List<PixelCollider>();
    }
    public class Projectile {
        public object Owner, Shooter;
        public GameObject gameObject=new GameObject();
        public Sprite sprite;
        public bool shouldRotate,IsReflectedBySword;
        public int LastReflectedSlashId;
        public Action<Projectile> OnDestruction;
    }
    public class KilledEnemiesBecomeProjectileModifier { public bool CompletelyBecomeProjectile; public Projectile BaseProjectile; }
    class EnemyState { public AIActor actor; public int floor; }
    public class Vector2 {
        public float x,y; public Vector2(float a,float b){x=a;y=b;}
        public static Vector2 zero=new Vector2(0,0);
        public float ToAngle(){return 0;}
    }
    public class Vector3 { public float x,y,z; public static Vector3 zero=new Vector3(); }
    public class Transform { public Vector3 position=new Vector3(); }
    class Quaternion { public static Quaternion Euler(float x,float y,float z){return new Quaternion();} }
    public class GameObject {
        public Projectile shot; public bool destroyed; public Vector3 position;
        public T GetComponent<T>() where T:class {return shot as T;}
    }
    enum Fault { None, Atlas, NoKey, Prefab, NoPrefab, Instantiate, NoShot, Sprite, Rejected, BeforeWatch, Capture, Erase }
    static Fault fault;
    static GameObject clone;
    static class UnityEngine {
        public static class Object {
            public static GameObject Instantiate(GameObject prefab,Vector3 pos,Quaternion rotation) {
                if (fault==Fault.Instantiate) throw new Exception("instantiate");
                clone=new GameObject{position=pos};
                if (fault!=Fault.NoShot) clone.shot=new Projectile{gameObject=clone,sprite=new Sprite(),
                    IsReflectedBySword=fault==Fault.BeforeWatch};
                return clone;
            }
            public static void Destroy(GameObject go){Check(go==clone && !go.destroyed,"unexpected destroy"); go.destroyed=true;}
        }
    }
    class CodeInstruction {
        public OpCode opcode; public object operand;
        public CodeInstruction(OpCode op,object arg){opcode=op;operand=arg;}
    }
    static class AccessTools {
        public static bool missing;
        public static FieldInfo Field(Type t,string name){return missing ? null : t.GetField(name);}
        public static MethodInfo Method(Type t,string name){return t.GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic);}
    }
    internal class RemoteProjectileExplosion { public Vector2 position,sourceNormal; }
    internal class RemoteProjectileCollision { public float x,y,normalX,normalY; }
    internal class Clip { public float fps; public Sprite[] frames; }
    internal class Prediction { public bool Active; }
    internal enum CoreDamageTypes { None }
    internal class NetworkProjectile {
        public uint id,birthGroupKey,sourceMillis; public int owner,clockCalibration;
        public ushort template,spriteId; public byte flags,kind,module,variant,terminalEffects;
        public Vector2 position,velocity,scale; public float damage,angle,stoppingTrailLifetime,createdAt,receivedAt,lastPacket,loopAnimElapsed;
        public CoreDamageTypes damageTypes;
        public Projectile projectile;
        public bool isTier0Reflectable;
        public RemoteProjectileExplosion terminalExplosion;
        public RemoteProjectileCollision terminalCollision;
        public Clip clientLoopClip;
        public Prediction reflectionPrediction=new Prediction();
        public void ResetForPool() { $resetIdentity539 } // Identity slice only; native reset state is not projected.
        $((MemberRange539 $projectilesLeaf 'EtgMultiplayerPlugin.NetworkProjectile' silence relocateFrame) -join [Environment]::NewLine)
        $($terminalStorage539.Replace('UnityEngine.Vector2','Vector2'))
    }
    internal static class Time { public static float unscaledTime=1; public static int frameCount; }
    static class BraveTime { public const float DeltaTime=0.02f; }
    static class Resources {
        public static object collection;
        public static int scans;
        public static T[] FindObjectsOfTypeAll<T>() { scans++; return (T[])collection; }
    }
    static class Mathf {
        public static float Repeat(float f,float n){return f%n;}
        public static float Max(float a,float b){return Math.Max(a,b);}
    }
    static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
    $stateField539
    $($replicaField539.Replace('global::EtgMultiplayer.', ''))
    internal struct ProjectileLifecyclePort {
        $portBasics
        $portRuntime539
        internal KilledEnemiesBecomeProjectileModifier FixtureFullStarModifier() { return owner.FullStarModifier(); }
        internal bool FixtureCreateRemoteProjectile(NetworkProjectile value) { return owner.CreateRemoteProjectile(value); }
        internal void FixtureReplayPrepared(uint id, NetworkProjectile value, byte effects) { owner.ReplayPreparedRemoteProjectileTerminal(id,value,effects); }
        internal void FixtureStopPresentation(Projectile value, bool tombstone, byte effects) { owner.StopRemoteProjectilePresentation(value,tombstone,effects); }
        internal void FixtureReturnRecord(NetworkProjectile value) { owner.ReturnClientNetworkProjectile(value); }
    }
    int ComparePendingProjectiles(uint left, uint right) { return projectileReplicaLifecycle.ComparePendingProjectiles(new ProjectileLifecyclePort(this),left,right); }
    internal struct ParticipantIdentityPort { $identityPort539 }
    EtgMultiplayerPlugin() {
        sessionAuthority.RestoreHost();
        sessionAuthority.InstallEpoch(19u);
        wireAdmission.BeginHost(new Guid(27,0,0,new byte[8]));
    }
    static EtgMultiplayerPlugin NewFixtureClient() {
        var client = new EtgMultiplayerPlugin();
        client.InstallFixtureClient();
        return client;
    }
    void InstallFixtureClient() {
        // Recorded transport/admission inputs. The predicates and namespaces
        // consumed by the real ACK code still belong to production owners.
        manualPeer = new PeerHandle { id=5 };
        HasManualPeer = manualPeer.IsValid;
        localOriginBinding=67u;
        sessionAuthority.PrepareJoin();
        sessionAuthority.AssignSlot(1);
        sessionAuthority.AcceptClientEpoch(19u);
        sessionAuthority.PublishClientFloor(3);
        wireAdmission.AcceptClient(new Guid(28,0,0,new byte[8]));
    }
    bool TryFindEnemyActor(AIActor actor,out int id) { id=17; return true; }
    AIActor ResolveEnemyTemplate(int id) { return null; }
    internal class PunchoutGunController {}
    readonly Dictionary<uint,PendingEnemyHit> pendingEnemyHits = new Dictionary<uint,PendingEnemyHit>(HitCapacity);
    Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    HashSet<uint> localProjectileContacts=new HashSet<uint>();
    HashSet<int> missingEnemyIds=new HashSet<int>();
    List<byte[]> packets=new List<byte[]>();
    bool birthGroupOff=true,birthGroupScanCapture;
    int birthGroupLateCaptures,birthGroupPrepareFailures;
    internal class Ledger {
        public int HeldInPendingCount,Recalibrations;
        public void NotePrepareFailed(uint k,uint id,float t){}
        public void NoteReleased(uint k,uint id,float t){}
        public void NoteCommitTombstoned(uint k,uint id,float t){}
    }
    static class ProjectileReflectionAgunimNative { public static bool IsReflectable(Projectile p){return false;} }
    static class DrawSmoothing { public static void Clear(Projectile p){} }
    readonly string[] hitSourceBySlot=new string[2];
    class Peer { $fixturePeer539 }
    public class PixelCollider {}
    public class Knockback {
        public static implicit operator bool(Knockback k){return k!=null;}
        public void ApplyKnockback(Vector2 v,float f){}
    }
    class FreezeHitAction {}
    enum DamageCategory { Normal, BlackBullet, Unstoppable }
    const byte EnemyHitDevolver=4, EnemyHitFreeze=8, EnemyHitWolf=12, EnemyHitNativeBlueGuon=16,
        EnemyHitNativePlayerExplosion=20, EnemyHitNativePlayerChainLightning=24, EnemyHitNativePlayerLifeOrbBurst=28,
        EnemyHitNativePlayerInstantEffect=32, EnemyHitNativePlayerKnife=64, EnemyHitNativePlayerSword=128;
    int damageCalls;
    bool capturedWhileIntact;
    string error;
    List<byte[]> replies=new List<byte[]>();
    System.Diagnostics.Stopwatch profileClock=new System.Diagnostics.Stopwatch();
    static class StringTableManager { public static string GetEnemiesString(string key){return key;} }
    static bool IsFinite(float f){return !float.IsNaN(f) && !float.IsInfinity(f);}
    readonly List<byte[]> replyBuffers = new List<byte[]>();
    readonly List<PeerHandle> replyDestinations = new List<PeerHandle>();
    void SendWorldPacket(byte[] packet,PeerHandle source) {
        // Capture serialized bytes at the transport seam, separately from the
        // reference used by the cached terminal-reply ownership assertion.
        replyDestinations.Add(source); replyBuffers.Add(packet); replies.Add((byte[])packet.Clone());
    }
    void ApplyRemoteEnemyDamage(HealthHaver health,float damage,params object[] extra){damageCalls++;health.hp-=damage;}
    string[] ReadDevolverTargets(byte[] b){return null;}
    FreezeHitAction[] ReadFreezeHitActions(byte[] b){return null;}
    void ApplyRemoteDevolver(AIActor actor,string[] targets,int slot){}
    void ApplyRemoteFreezeHits(AIActor actor,FreezeHitAction[] actions,int slot){}
    double ProfileSeconds(long t){return 0;}
    void ProfileCombatHit(double a,double b){}
    void PerfDeferredWork(double ms,string name){}
    void PerfBusinessApplied(float at,string name){}
    void LogBoth(string message){error=message;}
    static void ForgetFiredShot(Projectile p){}
    void RestoreProjectileRange(Projectile p){}
    void ForgetShadowProjectile(Projectile p){}
    void RetireHostProjectileReflection(Projectile p,bool b=true){}
    void ForgetLocalPlayerShot(Projectile p){}
    void RestorePreparedDestroyedState(uint id,Projectile p){}
    void QueueProjectileContact(uint id,bool b){}
    void RetireMineFlayerTrail(uint id){}
    void RemoveMineFlayerTrailCapture(uint id){}
    void ForgetMeduziProjectileVisual(uint id){}
    void RememberClientReflectionProjection(Projectile p,uint id){}
    void StopRemoteProjectilePresentation(Projectile p,bool b,byte t,bool c=false){}
    void RestoreReusedComponentState(Projectile p){}
    void ReplayPreparedRemoteProjectileTerminal(uint id,NetworkProjectile p,byte t){}
    void AbandonPreparedProjectile(NetworkProjectile p,bool b){}
    void PerfDangerTerminal(double ms){}
    void AbortClientReflectionPrediction(NetworkProjectile p,string reason){}
    bool TryReturnProjectileToPool(Projectile p){return true;}
    bool NativeReflectionQuarantined(Projectile p){return fault==Fault.Rejected;}
    void EnsureHostProjectileReflection(Projectile p){if(fault==Fault.BeforeWatch)throw new Exception("before watch");}
    NetworkProjectile RentHostNetworkProjectile(){return new NetworkProjectile();}
    $rentBridge539
    $runtimeNewRecord
    void ReturnHostNetworkProjectile(NetworkProjectile s){}
    $returnBridge539
    $poolLimit539
    void MarkHostProjectileSent(NetworkProjectile s,float t){}
    void CaptureBirthGroupMember(NetworkProjectile s,uint t){throw new Exception("expected single capture");}
    uint SourceMillisNow(){return 1000;}
    bool BroadcastWorldPacket(byte[] p){packets.Add((byte[])p.Clone());return true;}
    void ReadHostProjectile(NetworkProjectile s) {
        if(fault==Fault.Capture)throw new Exception("capture");
        EnemyState enemy;
        if(enemyStates.TryGetValue(s.owner,out enemy))
            capturedWhileIntact=enemy.actor.specRigidbody.enabled && !enemy.actor.erased;
        s.position=new Vector2(12,23); s.velocity=new Vector2(-4,2); s.scale=new Vector2(1,1);
        s.flags=2; s.damage=5.5f; s.spriteId=(ushort)s.projectile.sprite.spriteId;
    }
    static Clip FindLoop(NetworkProjectile p,int id,bool host,out int anchor){throw new Exception("corpse entered loop");}
    KilledEnemiesBecomeProjectileModifier modifier=new KilledEnemiesBecomeProjectileModifier {BaseProjectile=new Projectile()};
    KilledEnemiesBecomeProjectileModifier FullStarModifier(){
        if(fault==Fault.Prefab)throw new Exception("prefab");
        return modifier;
    }
    internal sealed class ProjectileReplicaLifecycle {
        $rent539
        $return539
        internal void TickPendingForFixture(Port port) {
            $($pass.Replace('ReturnClientNetworkProjectile(port, state)', 'port.FixtureReturnRecord(state)').Replace('CreateRemoteProjectile(port, state)', 'port.FixtureCreateRemoteProjectile(state)'))
        }
        $($prefab.Replace('Port.FullStarModifier()', 'port.FixtureFullStarModifier()'))
            throw new Exception("unexpected non-corpse");
        }
        $retirement539
    }
    static void AcceptLoopSnapshot(NetworkProjectile state, ushort id) { ProjectileReplicaLifecycle.AcceptLoopSnapshot(state,id); }
    static void ApplyLoopSprite(NetworkProjectile state, float dt) { ProjectileReplicaLifecycle.ApplyLoopSprite(state,dt); }
    $ack
    $parts
    static void Check(bool ok,string name) { if (!ok) throw new Exception(name); }
    // Preserve the receiver's first-sighting and refresh logic on repeated samples.
    NetworkProjectile Receive(byte[] packet,uint id) {
        NetworkProjectile previous;
        bool existed=projectilesState.pendingProjectiles.TryGetValue(id,out previous);
        float arrivedAt=Time.unscaledTime;
        ProjectileSnapshotRouter.IRuntime runtime=this;
        $receive
        state.id=id; state.owner=BitConverter.ToUInt16(packet,20); state.kind=packet[22];
        state.template=BitConverter.ToUInt16(packet,24); state.module=packet[26]; state.variant=packet[27];
        AcceptLoopSnapshot(state,BitConverter.ToUInt16(packet,52));
        $refresh
        projectilesState.pendingProjectiles[id]=state;
        return state;
    }
    int createCalls;
    bool CreateRemoteProjectile(NetworkProjectile state) {
        createCalls++;
        var atlas=ResolveCorpseCollection(state,null);
        Check(atlas!=null && modifier.BaseProjectile!=null,"unresolved spawn consumed creation slot");
        state.projectile=new Projectile{sprite=new Sprite{Collection=atlas,spriteId=state.spriteId}};
        WatchProjectile(state.projectile);
        projectilesState.remoteProjectiles[state.id]=state;
        projectilesState.remoteProjectileIds[state.projectile]=state.id;
        return true;
    }
    void Tick() {
        Time.frameCount++;
        projectilesState.scratchPendingProjectileIds.Clear();
        var port=new ProjectileLifecyclePort(this);
        projectileReplicaLifecycle.TickPendingForFixture(port);
    }
    static void Reject(NetworkProjectile state,ushort id,string label) {
        Sprite sprite=state.projectile.sprite;
        int writes=sprite.writes,old=sprite.spriteId;
        ushort anchor=state.spriteId;
        AcceptLoopSnapshot(state,id);
        Check(state.spriteId==anchor && sprite.writes==writes && sprite.spriteId==old,"snapshot wrote "+label);
        // Exercise presentation independently, even if a formerly valid frame goes bad.
        state.spriteId=id;
        ApplyLoopSprite(state,0.1f);
        Check(sprite.writes==writes && sprite.spriteId==old,"presentation wrote "+label);
        state.spriteId=anchor;
    }
    static void TestFrames(NetworkProjectile state,tk2dSpriteCollectionData atlas,tk2dSpriteCollectionData wrong) {
        Sprite sprite=state.projectile.sprite;
        sprite.Collection=null; Reject(state,1,"missing atlas");
        sprite.Collection=wrong; Reject(state,1,"wrong atlas");
        sprite.Collection=atlas;
        var defs=atlas.spriteDefinitions;
        atlas.spriteDefinitions=null; Reject(state,1,"missing definitions");
        atlas.spriteDefinitions=defs;
        Reject(state,3,"out of range");
        defs[1]=null; Reject(state,1,"null definition");
        defs[1]=new tk2dSpriteDefinition{name=null}; Reject(state,1,"null name");
        defs[1].name=""; Reject(state,1,"empty name");
        defs[1].name="other"; defs[1].enabled=false; Reject(state,1,"invalid definition");
        defs[1].enabled=true;
        // Platform-atlas divergence: raw collection looks valid while collection.inst is null or invalid.
        atlas.forceNullInst=true; Reject(state,1,"null platform inst");
        atlas.forceNullInst=false;
        var badInst=new tk2dSpriteCollectionData();
        badInst.spriteDefinitions[1]=null;
        atlas.platformInst=badInst; Reject(state,1,"invalid platform inst frame");
        var goodInst=new tk2dSpriteCollectionData();
        atlas.platformInst=goodInst;
        atlas.spriteDefinitions=null;
        int writes=sprite.writes;
        AcceptLoopSnapshot(state,1);
        ApplyLoopSprite(state,0.1f);
        Check(sprite.spriteId==1 && sprite.writes==writes+1 && state.spriteId==1,"valid platform inst update");
        atlas.platformInst=null;
        atlas.spriteDefinitions=defs;
    }
    static void TestPending(byte[] packet,tk2dSpriteCollectionData atlas,tk2dSpriteCollectionData wrong) {
        var client=NewFixtureClient();
        Resources.collection=new tk2dSpriteCollectionData[]{wrong};
        Time.unscaledTime=10;
        var s=client.Receive(packet,1);
        Check(client.projectileReplicaLifecycle.ResolveProjectilePrefab(new ProjectileLifecyclePort(client),s,null)!=null && client.ResolveCorpseCollection(s,null)==null,"prefab only");
        client.Tick();
        for(int i=1;i<=6;i++) {
            Time.unscaledTime=10+i*0.25f;
            client.Receive(packet,1);
            client.Tick();
        }
        Check(client.projectilesState.pendingProjectiles.Count==1 && s.receivedAt==10 && s.lastPacket==11.5f &&
            client.projectilesState.pendingProjectileTemplateRetries==7 && client.createCalls==0,"deadline inclusive");
        Time.unscaledTime=11.51f;
        client.Receive(packet,1);
        client.Tick();
        Check(client.projectilesState.pendingProjectiles.Count==0 && client.projectilesState.pendingProjectileTemplateDrops==1 &&
            client.projectilesState.pendingProjectileOverflowDrops==0 && client.createCalls==0,"refresh cannot extend 1.5s deadline");

        Time.unscaledTime=20;
        for(uint i=1;i<=512;i++) client.Receive(packet,i);
        client.Tick();
        Check(client.projectilesState.pendingProjectiles.Count==512 && client.projectilesState.pendingProjectileOverflowDrops==0 &&
            client.createCalls==0,"capacity inclusive");
        // The 513th record has a different, loaded atlas. The first pass is bounded
        // to 512 entries; the next must reach and admit this younger record.
        Time.unscaledTime=20.1f;
        byte[] later=(byte[])packet.Clone();
        ProjectileWire.WriteUInt32(later,24,CorpseCollectionKey(wrong));
        client.Receive(later,513);
        client.Tick();
        Check(client.projectilesState.pendingProjectileOverflowDrops==512 && client.projectilesState.pendingProjectiles.Count==1 &&
            client.projectilesState.pendingProjectiles.ContainsKey(513) && client.createCalls==0,"overflow did not free queue");
        client.Tick();
        Check(client.projectilesState.remoteProjectiles.ContainsKey(513) && client.projectilesState.pendingProjectiles.Count==0 &&
            client.createCalls==1,"later spawn starved");

        Time.unscaledTime=21;
        // Exercise the resource scan, not an actor hint or a previously cached atlas.
        var platform=new tk2dSpriteCollectionData{spriteCollectionGUID=atlas.spriteCollectionGUID,
            spriteDefinitions=null,platformInst=atlas};
        Resources.collection=new tk2dSpriteCollectionData[]{
            new tk2dSpriteCollectionData{spriteCollectionGUID=atlas.spriteCollectionGUID,spriteDefinitions=null,throwInst=true},
            platform,
            new tk2dSpriteCollectionData{spriteCollectionGUID=atlas.spriteCollectionGUID,forceNullInst=true}};
        Projectile prefab=client.modifier.BaseProjectile;
        client.modifier.BaseProjectile=null;
        client.Receive(packet,514); client.Tick();
        Check(client.projectilesState.pendingProjectiles.ContainsKey(514) && client.createCalls==1,"atlas alone resolved");
        client.modifier.BaseProjectile=prefab;
        client.Tick();
        Check(client.projectilesState.remoteProjectiles.ContainsKey(514) && client.createCalls==2 &&
            client.projectilesState.remoteProjectiles[514].projectile.sprite.Collection==platform,"platform-only fallback resolution");
    }
    static void TestTwoKeyFallback(byte[] packet,tk2dSpriteCollectionData missingA,tk2dSpriteCollectionData validB) {
        var client=NewFixtureClient();
        var brokenB=new tk2dSpriteCollectionData{spriteCollectionGUID=validB.spriteCollectionGUID,
            spriteDefinitions=null,throwInst=true};
        Resources.collection=new[]{validB,brokenB};
        int scans=Resources.scans;
        byte[] b=(byte[])packet.Clone();
        ProjectileWire.WriteUInt16(b,20,TrapOwnerFamily); // No actor hint for either request.
        byte[] a=(byte[])b.Clone();
        ProjectileWire.WriteUInt32(a,24,CorpseCollectionKey(missingA));
        Time.unscaledTime=22;
        client.Receive(a,1);
        client.Receive(b,2);
        client.Tick();
        Check(client.projectilesState.scratchPendingProjectileIds[0]==1 && Resources.scans==scans+1 &&
            client.projectilesState.pendingProjectiles.ContainsKey(1),"missing A must scan first and stay pending");
        Check(client.projectilesState.pendingProjectiles.Count==1 && client.createCalls==1 && client.projectilesState.remoteProjectiles.ContainsKey(2) &&
            client.projectilesState.remoteProjectiles[2].projectile.sprite.Collection==validB,
            "A's scan clobbered valid B with a throwing same-GUID atlas");
    }
    static void TestTranspiler() {
        var field=typeof(Projectile).GetField("shouldRotate");
        var store=new CodeInstruction(OpCodes.Stfld,field);
        foreach(int count in new[]{0,2}) {
            var bad=new List<CodeInstruction>();
            for(int i=0;i<count;i++) bad.Add(store);
            try { new List<CodeInstruction>(CorpseConversion.Transpiler(bad)); throw new Exception("accepted wrong store count"); }
            catch(InvalidOperationException) {}
            Check(store.opcode==OpCodes.Stfld && store.operand==field,"partial rewrite");
        }
        AccessTools.missing=true;
        try { new List<CodeInstruction>(CorpseConversion.Transpiler(new[]{store})); throw new Exception("accepted missing field"); }
        catch(MissingFieldException) {}
        finally { AccessTools.missing=false; }
        var patched=new List<CodeInstruction>(CorpseConversion.Transpiler(new[]{store}));
        Check(patched.Count==2 && patched[0].opcode==OpCodes.Ldarg_2 && patched[1].opcode==OpCodes.Call &&
            ((MethodInfo)patched[1].operand).Name=="Finish","single store hook");
    }
    void TestHost(Fault failure,bool deferred) {
        fault=failure; clone=null;
        string label=(deferred ? "deferred " : "inline ")+fault;
        var atlas=new tk2dSpriteCollectionData{spriteCollectionGUID=fault==Fault.NoKey ? "" : "death",throwInst=fault==Fault.Atlas};
        var actor=new AIActor();
        actor.healthHaver=new HealthHaver{aiActor=actor};
        var victim=actor.specRigidbody=new SpeculativeRigidbody{aiActor=actor,sprite=new Sprite{Collection=atlas,spriteId=2}};
        enemyStates[17]=new EnemyState{actor=actor};
        if(fault==Fault.NoPrefab)modifier.BaseProjectile=null;
        hostHitBudget=deferred ? 0 : 1;
        var peer=new Peer{assignedSlot=1,originBinding=67u};
        var source=new PeerHandle{id=5};
        var packet=new byte[32]; packet[4]=MsgEnemyHit; packet[5]=1;
        WriteCombatUInt16(packet,8,17); WriteCombatUInt16(packet,10,ushort.MaxValue);
        WriteCombatUInt32(packet,12,37); WriteCombatSingle(packet,16,5); WriteCombatUInt32(packet,28,EnemyHitCorpse);
        HandleEnemyHit(packet,source,peer);
        var history=hitHistories[peer];
        int terminalIndex=0;
        if(deferred) {
            HandleEnemyHit(packet,source,peer);
            Check(replies.Count==2 && damageCalls==0 && history.queued.Contains(37) &&
                deferredHostHitCount==1 && clone==null && !history.acknowledgements.ContainsKey(37),label+" queued retry");
            foreach (byte[] receipt in replies) Check(receipt.Length==32 && receipt[4]==0x21 && receipt[5]==0 &&
                receipt[6]==1 && receipt[7]==ProtocolRevision && BitConverter.ToUInt32(receipt,8)==0 &&
                BitConverter.ToUInt32(receipt,12)==0 && BitConverter.ToUInt32(receipt,16)==0 &&
                BitConverter.ToUInt32(receipt,20)==peer.originBinding && BitConverter.ToInt32(receipt,24)==hostFloorCounter &&
                BitConverter.ToUInt32(receipt,28)==37,label+" non-terminal queue receipt");
            terminalIndex=replies.Count;
            DrainHitRecords(1);
        }
        Check(replies.Count==terminalIndex+1 && history.seen[37]==37 && history.queued.Count==0 && deferredHostHitCount==0 &&
            history.acknowledgements[37]==replyBuffers[terminalIndex] && BitConverter.ToUInt32(replies[terminalIndex],8)==37 &&
            BitConverter.ToSingle(replies[terminalIndex],12)==5 && BitConverter.ToSingle(replies[terminalIndex],16)==0,label+" applied ACK");
        GameObject first=clone;
        HandleEnemyHit(packet,source,peer);
        Check(replies.Count==terminalIndex+2 && replyBuffers[terminalIndex+1]==replyBuffers[terminalIndex] &&
            damageCalls==1 && appliedHitOrdinal==1 && history.order.Count==1 && clone==first,label+" cached retry");
        if(fault==Fault.None) {
            Check(actor.erased && !victim.enabled && capturedWhileIntact && !clone.destroyed &&
                clone.position==actor.transform.position && clone.shot.shouldRotate && clone.shot.sprite.Collection==atlas &&
                projectilesState.hostProjectiles.Count==1 && projectilesState.hostProjectileIds.ContainsKey(clone.shot),label+" commit");
        } else {
            Check(!actor.erased && !actor.StealthDeath && victim.enabled && victim.sprite.Collection==atlas && victim.sprite.spriteId==2 &&
                projectilesState.hostProjectiles.Count==0 && projectilesState.hostProjectileIds.Count==0 && projectilesState.watchedProjectiles.Count==0,label+" preserved victim");
            bool beforeClone=fault==Fault.Atlas || fault==Fault.NoKey || fault==Fault.Prefab ||
                fault==Fault.NoPrefab || fault==Fault.Instantiate;
            Check(beforeClone ? clone==null : clone!=null && clone.destroyed,label+" clone cleanup");
            if(fault==Fault.Atlas || fault==Fault.Prefab || fault==Fault.Sprite || fault==Fault.Capture ||
                fault==Fault.BeforeWatch || fault==Fault.Instantiate || fault==Fault.Erase)
                Check(error!=null && error.StartsWith("ConvertRemoteCorpse failed:"),label+" contained exception");
        }
        fault=Fault.None;
    }
    static void TestWaitingAck() {
        var host=new EtgMultiplayerPlugin();
        var client=NewFixtureClient();
        host.sessionAuthority.PublishHostFloor(client.myFloor);
        var pending=client.ReserveHit(37,false);
        pending.session=client.wireSessionId; pending.epoch=client.sessionEpoch; pending.floor=client.myFloor;
        pending.slot=client.mySlot; pending.peer=client.manualPeer; pending.origin=client.LocalOriginBinding();
        pending.expires=Time.unscaledTime+1f; pending.initialIndex=-1;
        client.PublishHit(pending);
        float initial=pending.expires;
        host.ReplyToEnemyHit(null,client.manualPeer,new Peer{assignedSlot=1,originBinding=pending.origin},37);
        Check(host.replyDestinations.Count==1 && host.replyDestinations[0].Equals(client.manualPeer),"queue receipt transport destination");
        byte[] receipt=host.replies[0];
        byte[] wrong=(byte[])receipt.Clone();
        WriteCombatUInt32(wrong,20,pending.origin+1);
        client.HandleEnemyHitAck(wrong);
        Check(pending.expires==initial && client.pendingEnemyHits.Count==1,"wrong origin refreshed queue lease");
        wrong=(byte[])receipt.Clone();
        WriteCombatUInt32(wrong,24,(uint)(pending.floor+1));
        client.HandleEnemyHitAck(wrong);
        Check(pending.expires==initial && client.pendingEnemyHits.Count==1,"wrong floor refreshed queue lease");
        pending.peer=new PeerHandle { id=6 };
        client.HandleEnemyHitAck(receipt);
        Check(pending.expires==initial && client.pendingEnemyHits.Count==1,"valid receipt renewed wrong pending peer");
        pending.peer=client.manualPeer;
        pending.epoch=client.sessionEpoch+1u;
        client.HandleEnemyHitAck(receipt);
        Check(pending.expires==initial && client.pendingEnemyHits.Count==1,"valid receipt renewed wrong pending epoch");
        pending.epoch=client.sessionEpoch;
        client.HandleEnemyHitAck(receipt);
        Check(client.pendingEnemyHits.Count==1 && pending.expires==Time.unscaledTime+8f,
            "valid queue receipt must renew but not retire");
    }

    static void TestOwnedPool() {
        var a=NewFixtureClient(); var b=NewFixtureClient();
        var recordA=new NetworkProjectile { id=31u }; var recordB=new NetworkProjectile { id=31u };
        a.projectilesState.clientProjectileStatePool.Push(recordA);
        b.projectilesState.clientProjectileStatePool.Push(recordB);
        var fromA=((ProjectileSnapshotRouter.IRuntime)a).NewRecord();
        Check(object.ReferenceEquals(fromA,recordA) && a.projectilesState.clientProjectileStatePool.Count==0 &&
            object.ReferenceEquals(b.projectilesState.clientProjectileStatePool.Peek(),recordB),"borrow exact own pool object");
        a.projectilesState.pendingProjectiles[fromA.id]=fromA;
        a.ReturnClientNetworkProjectile(fromA);
        Check(a.projectilesState.clientProjectileStatePool.Count==0 && fromA.id==31u,"pending owner prevents return");
        a.projectilesState.pendingProjectiles.Remove(fromA.id);
        a.ReturnClientNetworkProjectile(fromA);
        Check(fromA.id==0u && object.ReferenceEquals(a.projectilesState.clientProjectileStatePool.Peek(),recordA) &&
            b.projectilesState.clientProjectileStatePool.Count==1 &&
            object.ReferenceEquals(b.projectilesState.clientProjectileStatePool.Peek(),recordB),"return exact object to original port only");
        Check(object.ReferenceEquals(((ProjectileSnapshotRouter.IRuntime)b).NewRecord(),recordB) &&
            object.ReferenceEquals(((ProjectileSnapshotRouter.IRuntime)a).NewRecord(),recordA),"both pools retain independent object identity");
    }
    public static void Run() {
        TestOwnedPool();
        TestWaitingAck();
        TestTranspiler();
        foreach(Fault failure in Enum.GetValues(typeof(Fault))) {
            new EtgMultiplayerPlugin().TestHost(failure,false);
            new EtgMultiplayerPlugin().TestHost(failure,true);
        }
        EtgMultiplayerPlugin x = Instance;
        var m = new KilledEnemiesBecomeProjectileModifier { CompletelyBecomeProjectile=true };
        var atlas = new tk2dSpriteCollectionData { spriteCollectionGUID="enemy-death" };
        var wrong = new tk2dSpriteCollectionData { spriteCollectionGUID="placeholder" };
        var victim = new SpeculativeRigidbody { aiActor=new AIActor(), sprite=new Sprite { Collection=atlas,spriteId=2 } };
        var shot = new Projectile { sprite=victim.sprite };
        Check(CorpseConversion.Prefix(m,victim,true),"host native conversion");
        CorpseConversion.Finish(shot,true,victim); CorpseConversion.Finish(shot,true,victim);
        Check(shot.Owner==null && shot.Shooter==null && shot.shouldRotate && x.packets.Count==1,"ownerless capture");
        uint id=x.projectilesState.hostProjectileIds[shot];
        Check(id!=0 && x.projectilesState.hostProjectiles.Count==1 && x.projectilesState.hostProjectiles[id].projectile==shot &&
            x.projectilesState.watchedProjectiles.Contains(shot) && shot.OnDestruction!=null,"real host registration");
        byte[] r=x.packets[0];
        Check(r.Length==16+52 && r[4]==0x30 && r[6]==1 && BitConverter.ToUInt32(r,16)==id,"snapshot envelope");
        var client=NewFixtureClient();
        var state=client.Receive(r,id);
        Check(state.kind==CorpseProjectileKind && state.owner==17 && state.spriteId==2 && r[23]==2,"descriptor");
        Check(BitConverter.ToSingle(r,28)==12 && BitConverter.ToSingle(r,36)==-4 && BitConverter.ToSingle(r,44)==5.5f,"wire encodes injected motion/damage (not Unity capture)");
        Resources.collection=new tk2dSpriteCollectionData[]{wrong,atlas};
        client.Tick();
        Check(client.projectilesState.remoteProjectiles[id].projectile.sprite.Collection==atlas,"dead victim alternate atlas");
        TestFrames(state,atlas,wrong);
        var destroy=shot.OnDestruction;
        destroy(shot); destroy(shot); OnWatchedProjectileDestroying(shot);
        Check(x.packets.Count==1 && x.projectilesState.scratchPlainRemoveIds.Count==1 && x.projectilesState.scratchPlainRemoveIds[0]==id,
            "duplicate destruction enqueued more than one plain removal or sent before flush");
        x.FlushPlainProjectileRemoves(); x.FlushPlainProjectileRemoves();
        Check(x.packets.Count==2 && shot.OnDestruction==null && x.projectilesState.watchedProjectiles.Count==0 &&
            x.projectilesState.hostProjectileIds.Count==0 && x.projectilesState.hostProjectiles.Count==0,"exactly one retirement");
        byte[] remove=x.packets[1];
        Check(remove.Length==12 && remove[4]==0x31 && remove[6]==1 && remove[7]==0 &&
            BitConverter.ToUInt32(remove,8)==id,"explicit flush serializes 0x31 identity (not frame scheduling)");
        var clientPort=new ProjectileLifecyclePort(client);
        client.projectileReplicaLifecycle.HandleProjectileRemove(clientPort,remove);
        client.projectileReplicaLifecycle.HandleProjectileRemove(clientPort,remove);
        Check(client.projectilesState.remoteProjectiles.Count==0 && client.projectilesState.remoteProjectileIds.Count==0 &&
            client.projectilesState.removedProjectileIds.Contains(id) && client.projectilesState.watchedProjectiles.Count==0,"direct lifecycle 0x31 handler only (not packet dispatch)");
        TestPending(r,atlas,wrong);
        TestTwoKeyFallback(r,wrong,atlas);
        x.InstallFixtureClient();
        Check(!CorpseConversion.Prefix(m,victim,true),"client duplicated native conversion");
        x.PublishHit(x.ReserveHit(1,false)); byte[] ack=new byte[24]; ack[8]=1;
        for(int i=0;i<2;i++) {
            var previous=x.combatHitScope.Ack;
            x.combatHitScope.BeginAck(x.CaptureHitAck(BitConverter.ToUInt32(ack,8)));
            try { x.HandleEnemyHitAck(ack); }
            finally { x.combatHitScope.RestoreAck(previous); }
        }
        Check(x.packets.Count==2 && x.pendingEnemyHits.Count==0,"duplicate terminal ACK direct handler only (dispatcher not projected)");
        m.CompletelyBecomeProjectile=false;
        Check(CorpseConversion.Prefix(m,victim,true),"Pinball suppressed");
        m.CompletelyBecomeProjectile=true; victim.sprite=null;
        Check(CorpseConversion.Prefix(m,victim,true),"sprite-less Pinball fallback suppressed");
    }
}
}
"@
if ($NormalSourceCompileOnly) {
    Compile539 $code 'CorpseProjectileHarness539'
    'PASS normal-source full harness C#5 compile only; historical native guard and runtime not executed.'
    return
}
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output 'PASS WC-G2 539 (offline): transpiler guards, host commit/rollback, inline/deferred ACK retries, platform and two-key fallback, registration, 0x30/0x31 retirement, atlas deadline/cap/fairness, pre-write validation, Pinball.'
