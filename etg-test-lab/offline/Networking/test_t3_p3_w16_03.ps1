#requires -Version 7.0
# W16-03: unchanged #2130 cases plus per-peer publication, admission and native
# materialization boundaries. All assemblies, datagrams and engine doubles are in memory.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Unit($name) {
    $files = @(Get-ChildItem -LiteralPath $src -File -Recurse -Filter "EtgMultiplayer$name.cs")
    if ($files.Count -ne 1) { throw "Missing/ambiguous unit: $name" }
    $s = if ($name -ceq 'Projectiles') {
        & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $src -Domain Projectiles
    } else { [IO.File]::ReadAllText($files[0].FullName) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opts)
    $bad = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($bad) { throw "$name C# 5: $bad" }
    $tree.GetRoot().Members[0]
}
function Pick($scope,[string[]]$names) {
    foreach ($name in $names) {
        $m = @($scope.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or
            $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if (!$m.Count) { throw "Missing production member: $name" }
        foreach ($n in $m) { $n.ToString() }
    }
}
function Replace-One([string]$s,[string]$old,[string]$new) {
    if ($s.IndexOf($old,[StringComparison]::Ordinal) -lt 0 -or
        $s.IndexOf($old,[StringComparison]::Ordinal) -ne $s.LastIndexOf($old,[StringComparison]::Ordinal)) {
        throw "Missing/ambiguous fixture input: $old"
    }
    $s.Replace($old,$new)
}

$replicas = Unit ProjectileReflectionReplicas
if ($replicas.Name.ToString() -cne 'EtgMultiplayer' -or $replicas.Members.Count -ne 1 -or
    $replicas.Members[0].Identifier.Text -cne 'ProjectileReflectionReplicaFlow' -or
    $replicas.Members[0].Modifiers.ToString() -cne 'internal static') { throw 'Replica flow owner' }
$units = @(
    foreach ($name in 'Protocol','ReliableStream','ProjectileReflectionHandoff','ProjectileReflectionDelivery',
        'ProjectileReflectionMessages','ProjectileReflectionObservation','ProjectileReflectionState',
        'ProjectileReflectionReplicaState','ProjectileReflectionAgunim') { (Unit $name).ToString() }
    $replicas.ToString()
)
$native = (Unit ProjectileReflectionNative).Members[0]
$world = (Unit Projectiles).Members[0]
$leaseUnit = Unit ProjectileReflectionLeaseDiscovery
$leaseAliases = @($leaseUnit.Parent.Usings | Where-Object Alias | ForEach-Object { $_.ToString() })
$leaseSource = $leaseUnit.ToString().Insert($leaseUnit.OpenBraceToken.Span.End - $leaseUnit.Span.Start,
    [Environment]::NewLine + ($leaseAliases -join [Environment]::NewLine))
$transport = (Unit PlayerChainLightningDamage).Members[0]
$transportFlow = (Unit ProjectileReflectionTransport).Members[0]
$trapBridge = (Unit ProjectileTrapBridge).Members[0]
$snapshotRoute = (Unit ProjectileSnapshotRoute).Members[0]
$transportSource = 'namespace EtgMultiplayer { internal static class ReflectionTransportFlow { ' +
    ((Pick $transportFlow @('ScopeState','PeerState','IPort','Due','DropChannel','ClosePeer')) -join [Environment]::NewLine) + ' } }'
$routerSource = 'namespace EtgMultiplayer { internal static class ProjectileSnapshotRouter { ' +
    (Pick $snapshotRoute @('IsNewer')) + ' } }'
$callers = (Unit ProjectileReflectionCallers).Members[0]
$stack = $callers.Members | Where-Object { $_.Identifier.Text -ceq 'ReflectionCallerStackCore' }
if ($callers.Identifier.Text -cne 'EtgMultiplayerPlugin') { throw 'Caller adapter owner' }

$parts = @(
    Pick $native @('NativeReflectionMetrics','nativeReflectionMetrics','NativeReflectionSnapshot','NativeReflectionCall','NativeReflectionQuarantine',
        'HostProjectileReflection','AdoptedReflectionResult','HostReflectionCurrent','HostReflectionObjectCurrent',
        'EnsureHostProjectileReflection','RetireHostProjectileReflection','ClearHostProjectileReflections',
        'SuspendNativeReflection','ResumeNativeReflection','NativeReflectionQuarantined','FindNativeReflectionQuarantine',
        'QuarantineNativeReflection','QuarantineUnsettledNativeReflection','StopNativeReflectionObject','ReflectionHash',
        'ReflectionReferenceHash','ReflectionFloatHash','CaptureNativeReflection','CaptureNativeReflectionFrame',
        'SetProjectileBlackBullet','ApplyReflectionObservation','ReproduceGrantedClientReflection','FinishProjectileReflection',
        'FindAdoptedReflectionResult','HandleProjectileReflectionApplied')
    Pick $world @('ClientReflectionPredictionPhase','ClientReflectionPredictionState','NetworkProjectile',
        'RemoteProjectileCollision','RemoteProjectileExplosion')
    Pick (Unit PlayerProjectileTargets).Members[0] @('IsProjectileSampleNewer')
    Pick $transport @('ReleaseLeaseChannel','ReflectionTransportDue','CloseReflectionTransportPeer','ReflectionTransportScope','ReflectionTransportPeer')
    Pick $callers @('reflectionCallerStack')
    'private sealed class ReflectionCallerStackCore {'
    Pick $stack @('nativeReflectionCaller','Clear')
    '}'
    Pick $native @('ReleaseLeaseLifetime','CaptureLeaseBirth','InvalidateLeaseBirth','MarkLeaseTopologyDirty',
        'RememberClientReflectionProjection','RememberedClientReflectionProjection','ForgetClientReflectionBirth',
        'NativeReflectionSpawn','ProjectileReflectionSpawnPrefix','ProjectileReflectionSpawnObserveFinalizer',
        'ProjectileReflectionSpawnFinalizer')
    Pick $callers @('reflectionSnapshotsPublished','reflectionReplicaComponentsRestored','ProjectileReflectionReplicasState',
        'projectileReflectionReplicasState','reflectionPublications','reflectionSnapshotSources','ReflectionReplicaAdapter',
        'NoteReflectionSnapshot','RetireReflectionSnapshot','PublishProjectileReflectionSnapshots','ApplyPendingProjectileReflectionSnapshots',
        'HandleProjectileReflectionSnapshot','ApplyProjectileReflectionSnapshot','ApplyProjectileReflectionComponents',
        'LeaseSnapshotChanged','LeaseReplicaMaterialized')
    Pick $trapBridge @('ReleaseLeaseChannel','ReleaseLeaseLifetime','CaptureLeaseBirth',
        'InvalidateLeaseBirth','MarkLeaseTopologyDirty','PendingReflectionLeaseQuery',
        'TierZeroProjectileLeaseFlushCore','tier0LeaseFlush','ReflectionLeases','LeaseDiscoveryClient',
        'LeaseDiscoveryLifetime','LeaseRemoteProjectiles','TryGetLeaseProjectileId','LeasePeerCurrent',
        'IsManualLeasePeer','LeaseQueriesFor','ReadLeaseObjectIdentity','ReadHostProjectileReflectionLease',
        'LeaseSnapshotChanged','LeaseReplicaMaterialized','RetireProjectileReflectionLease',
        'QueueProjectileReflectionLeaseQueries','ApplyProjectileReflectionLeaseReply','reflectionLeaseQueries',
        'reflectionLeasePrefetch')
)
$reader = @($snapshotRoute.Members | Where-Object {
    $_.Identifier.ValueText -ceq 'Receive' -and $_.ParameterList.Parameters.Count -eq 5
})
if ($reader.Count -ne 1) { throw 'Expected one real ProjectileSnapshotRouter.Receive/5' }
$reader = $reader[0]
$handler = @((Unit PlayerProjectileTargets).Members[0].Members | Where-Object {
    $_.Identifier.ValueText -ceq 'HandleProjectileSnapshot' -and $_.ParameterList.Parameters.Count -eq 1
})
if ($handler.Count -ne 1) { throw 'Expected one real HandleProjectileSnapshot/1' }
$routeForward = @($handler[0].Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
    $_.Expression.Expression.ToString() -ceq 'ProjectileSnapshotRouter.Receive' -and
    $_.Expression.ArgumentList.Arguments.Count -eq 5
})
if ($routeForward.Count -ne 1 -or $handler[0].Body.Statements.Count -ne 1) {
    throw 'HandleProjectileSnapshot no longer directly calls the selected Receive overload'
}
$routeArguments = @($routeForward[0].Expression.ArgumentList.Arguments | ForEach-Object { $_.Expression.ToString() })
$expectedArguments = @('this','projectilesState',$handler[0].ParameterList.Parameters[0].Identifier.ValueText,
    'ProjectileSourceOffset','CorpseProjectileKind')
if (($routeArguments -join ',') -cne ($expectedArguments -join ',')) {
    throw 'Snapshot receiver no longer uses the same runtime, state and packet contract'
}
$recordLoop = @($reader.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] })
if ($recordLoop.Count -ne 1 -or $recordLoop[0].Statement -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax]) {
    throw 'Expected the direct snapshot record loop'
}
$statements = @($recordLoop[0].Statement.Statements)
$statementPositions = [Collections.Generic.List[int]]::new()
function Statement($pattern) {
    $n = @($statements | Where-Object { $_.ToString() -cmatch $pattern })
    if ($n.Count -ne 1) { throw "Missing/ambiguous world statement: $pattern" }
    $statementPositions.Add($n[0].SpanStart)
    $n[0].ToString()
}
# Read the original fixture as data, not a script to edit or execute. Its engine
# doubles and both complete #2130 cases are reused without changing their assertions.
$tokens = $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot '../Gameplay/test_plan_2130_reflection_watermark.ps1'),[ref]$tokens,[ref]$errors)
$fixture = @($ast.FindAll({param($n) $n -is [Management.Automation.Language.StringConstantExpressionAst] -and
    $n.Value.Contains('public static string RunWatermark2130()')},$true))
if ($errors -or $fixture.Count -ne 1) { throw 'Missing #2130 C# fixture' }
$s = $fixture[0].Value
$s = Replace-One $s '/*MEMBERS*/' ($parts -join [Environment]::NewLine)
$s = Replace-One $s '/*MOTION*/' (Pick (Unit ProjectileMotion) @('ProjectileMotionHistory'))
$s = Replace-One $s '/*GATE*/' ((Statement '^if \(existed && !IsNewer\(').Replace('!IsNewer(', '!ProjectileSnapshotRouter.IsNewer('))
$commit = @(
    Statement '^state\.position = position;'
    Statement '^state\.sequence = sequence;'
    Statement '^state\.lastPacket = arrivedAt;'
    Statement '^state\.motion\.Add\(position\.x,'
)
for ($i = 1; $i -lt $statementPositions.Count; $i++) {
    if ($statementPositions[$i] -le $statementPositions[$i-1]) { throw 'Snapshot gate/commit order changed' }
}
$s = Replace-One $s '/*COMMIT*/' ($commit -join [Environment]::NewLine)
$probe = @($ast.FindAll({param($n) $n -is [Management.Automation.Language.StringConstantExpressionAst] -and
    $n.Value.Contains('internal void FixtureCheckDetached(object node') -and
    $n.Value.Contains('partial class ReflectionLeaseDiscoveryFlow')},$true))
if ($probe.Count -ne 1) { throw 'Missing or ambiguous #2130 private lease witness' }
$leaseProbe = $probe[0].Value
$s = Replace-One $s 'int manualPeer=1, spawningRemoteProjectileReplica;' 'int manualPeer=1, spawningRemoteProjectileReplica; long reflectionTransportRetired;'
# The existing fixture has no pending predictions. Give the new exact-match vs
# skipped-version cases an observable pending query without changing the old assertions.
$s = Replace-One $s 'bool HasPendingClientReflectionFor(uint id,ulong version){return false;}' @'
uint probePendingId; ulong probePendingVersion; int probePendingCalls;
bool HasPendingClientReflectionFor(uint id,ulong version){
    probePendingCalls++;
    return id==probePendingId && version==probePendingVersion;
}
'@
$edge = @'
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        ProjectileReflectionDeliveryRoute HostRoute(byte slot) {
            return new ProjectileReflectionDeliveryRoute(wireSessionId,branch,incarnation,1,Guid.NewGuid(),
                new ProjectileReflectionParticipant(0,incarnation,12),new ProjectileReflectionParticipant(slot,Guid.NewGuid(),12));
        }

        static ProjectileReflectionReplicaState Record(ProjectileReflectionDeliveryRoute route, uint id, ulong version,
            uint world, int sprite) {
            ProjectileReflectionLease lease=new ProjectileReflectionLease(route.WireSession,route.Branch,route.AuthorityIncarnation,
                route.Floor,id,version);
            ProjectileReflectionParticipant host=route.Local.Slot==0 ? route.Local : route.Remote;
            ProjectileReflectionObservation obs=new ProjectileReflectionObservation { X=17,Speed=11,SpriteId=sprite,
                DirectionX=1,VelocityX=3,EnemyCollision=true,PlayerCollision=true,ScaleX=1,ScaleY=1,ScaleZ=1 };
            return ProjectileReflectionReplicaState.Create(lease,host,world,ProjectileReflectionStateCodec.Encode(lease,obs,null));
        }

        void PublicationCases() {
            Instance=this;
            var p=new ReflectionTransportPeer {handle=1,delivery=new ProjectileReflectionMessageDelivery(HostRoute(1))};
            var q=new ReflectionTransportPeer {handle=2,delivery=new ProjectileReflectionMessageDelivery(HostRoute(2))};
            reflectionTransportPeers.Add(p.handle,p); reflectionTransportPeers.Add(q.handle,q);
            for(uint id=1;id<=6;id++) {
                var native=new Projectile();
                hostProjectileIds.Add(native,id);
                hostProjectiles.Add(id,new NetworkProjectile {id=id,projectile=native});
                var e=EnsureHostProjectileReflection(native);
                var grant=Release(e,e.local,1);
                Check(e.endpoint.TryBeginExecution(grant),"begin " + id);
                ResumeNativeReflection(e);
                FinishProjectileReflection(new NativeReflectionCall {entry=e,grant=grant},true);
            }
            PublishProjectileReflectionSnapshots(p.delivery,p.publishedReflections);
            Check(p.delivery.OutboxCount==4 && p.publishedReflections.Count==4 && !reflectionPublications[1].complete,
                "four-item budget leaves only the first peer dirty");
            PublishProjectileReflectionSnapshots(p.delivery,p.publishedReflections);
            Check(p.delivery.OutboxCount==6 && reflectionPublications[1].complete && q.publishedReflections.Count==0,"finish one peer");
            PublishProjectileReflectionSnapshots(q.delivery,q.publishedReflections);
            PublishProjectileReflectionSnapshots(q.delivery,q.publishedReflections);
            Check(q.delivery.OutboxCount==6 && reflectionSnapshotsPublished==12,"independent second peer");
            for(int i=0;i<8192;i++) PublishProjectileReflectionSnapshots(p.delivery,p.publishedReflections);
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<8192;i++) PublishProjectileReflectionSnapshots(p.delivery,p.publishedReflections);
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(bytes==0 && reflectionSnapshotsPublished==12,"idle publish allocated "+bytes);

            // Same slot AND stream but a replacement versions table must not inherit completion.
            var replacement=new Dictionary<uint,ulong>();
            PublishProjectileReflectionSnapshots(p.delivery,replacement);
            Check(replacement.Count==4 && p.delivery.OutboxCount==10 && p.publishedReflections.Count==6,
                "watermark dictionary identity");
            PublishProjectileReflectionSnapshots(p.delivery,p.publishedReflections);
            var fresh=HostRoute(1);
            fresh=new ProjectileReflectionDeliveryRoute(fresh.WireSession,fresh.Branch,fresh.AuthorityIncarnation,1,
                fresh.Stream,p.delivery.Route.Local,p.delivery.Route.Remote);
            var busy=new ProjectileReflectionMessageDelivery(fresh);
            var msg=ProjectileReflectionMessageCodec.CreateSnapshot(Record(fresh,33,2,1,1));
            for(int i=0;i<ProjectileReflectionDeliveryChannel.Window;i++){
                ulong seq; Check(busy.TryEnqueue(msg,out seq),"fill outbox "+i);
            }
            p.delivery.Close();
            p.delivery=busy;
            p.publishedReflections.Remove(1);
            PublishProjectileReflectionSnapshots(busy,p.publishedReflections);
            Check(!reflectionPublications[1].complete && reflectionPublications[1].stream==fresh.Stream
                && p.publishedReflections.Count==5 && reflectionSnapshotsPublished==16,"changed stream/backpressure");
            var receiver=new ProjectileReflectionMessageDelivery(fresh.Reverse());
            int sent=busy.Flush(1,delegate(byte[] packet){
                byte[] ack,ignored;
                return receiver.Receive(packet,fresh.Local,out ack) && busy.Receive(ack,fresh.Remote,out ignored);
            },1);
            Check(sent==1 && busy.OutboxCount==ProjectileReflectionDeliveryChannel.Window-1,"actual ACK opens one slot");
            PublishProjectileReflectionSnapshots(busy,p.publishedReflections);
            Check(reflectionPublications[1].complete && p.publishedReflections.Count==6 && p.publishedReflections.ContainsKey(1)
                && busy.OutboxCount==ProjectileReflectionDeliveryChannel.Window && reflectionSnapshotsPublished==17,"retry publishes missing watermark");

            RetireReflectionSnapshot(4);
            Check(!p.publishedReflections.ContainsKey(4) && !q.publishedReflections.ContainsKey(4)
                && !reflectionSnapshotSources.ContainsKey(4) && p.publishedReflections.ContainsKey(5)
                && q.publishedReflections.ContainsKey(5),"retire one source id across active cursors");
            p.pendingReflections[5]=Record(p.delivery.Route,5,2,1,1);
            q.pendingReflections[5]=Record(q.delivery.Route,5,2,1,1);
            q.leaseQueries[5]=new PendingReflectionLeaseQuery();
            q.grantRetries.Enqueue(q.pendingReflections[5].Lease);
            CloseReflectionTransportPeer(p);
            Check(p.closed && p.delivery.Closed && p.publishedReflections.Count==0 && p.pendingReflections.Count==0
                && !reflectionTransportPeers.ContainsKey(1),"close retires only the specified peer");
            Check(!q.closed && !q.delivery.Closed && q.delivery.OutboxCount==6 && q.publishedReflections.Count==5
                && q.pendingReflections.Count==1 && q.leaseQueries.Count==1 && q.grantRetries.Count==1
                && reflectionTransportPeers[2]==q && reflectionSnapshotSources.Count==5,"other peer and sources unaffected");
        }

        void ReplayCases() {
            Instance=this;hosting=false;IsClient=true;
            var route=HostRoute(1).Reverse();
            var peer=new ReflectionTransportPeer {delivery=new ProjectileReflectionMessageDelivery(route)};
            var other=new ReflectionTransportPeer {delivery=new ProjectileReflectionMessageDelivery(HostRoute(1).Reverse())};
            var snap=Record(route,7,2,10,70000);
            Check(HandleProjectileReflectionSnapshot(peer,snap) && HandleProjectileReflectionSnapshot(other,snap)
                && peer.pendingReflections[7]==snap && other.pendingReflections[7]==snap,"metadata not materialized independently");
            long rejects=reflectionSnapshotsRejected;
            Check(HandleProjectileReflectionSnapshot(peer,Record(route,7,2,10,70000)) && reflectionSnapshotsRejected==rejects,
                "exact repeat pending");
            Check(HandleProjectileReflectionSnapshot(peer,Record(route,7,1,10,99)) && HandleProjectileReflectionSnapshot(peer,Record(route,7,2,11,99))
                && reflectionSnapshotsRejected==rejects+2 && peer.pendingReflections[7]==snap,"older lease and conflicting equal version");
            var foreign=new ProjectileReflectionDeliveryRoute(route.WireSession,Guid.NewGuid(),route.AuthorityIncarnation,route.Floor,
                Guid.NewGuid(),route.Local,route.Remote);
            var displaced=Record(foreign,7,4,12,99);
            var initial=peer.delivery;
            peer.delivery=new ProjectileReflectionMessageDelivery(foreign);
            Check(HandleProjectileReflectionSnapshot(peer,displaced) && peer.pendingReflections[7]==snap
                && reflectionSnapshotsRejected==rejects+3,"same id, different valid projectile identity");
            peer.delivery=initial;
            for(uint id=100;peer.pendingReflections.Count<ProjectileReflectionDeliveryChannel.Window;id++)
                Check(HandleProjectileReflectionSnapshot(peer,Record(route,id,1,10,-1)),"fill pending window "+id);
            var newer=Record(route,7,3,10,70000);
            Check(!HandleProjectileReflectionSnapshot(peer,Record(route,500,1,10,1)) && !peer.pendingReflections.ContainsKey(500)
                && peer.pendingReflections.Count==ProjectileReflectionDeliveryChannel.Window,"full window rejects new id");
            Check(HandleProjectileReflectionSnapshot(peer,newer) && peer.pendingReflections[7]==newer
                && other.pendingReflections[7]==snap,"full window accepts newer known id without touching sibling");

            var world=new NetworkProjectile {id=7,sequence=9,spriteId=5};
            pendingProjectiles[7]=world;
            removedProjectileIds.Add(100);
            ApplyPendingProjectileReflectionSnapshots(peer);
            Check(!peer.pendingReflections.ContainsKey(7) && !peer.pendingReflections.ContainsKey(100)
                && peer.pendingReflections.Count==ProjectileReflectionDeliveryChannel.Window-2 && other.pendingReflections[7]==snap
                && projectileReflectionReplicasState.pendingReflectionScratch.Count==0,"drain only committed/retired metadata of this peer");
            Check(world.reflection==newer && world.sequence==10 && world.position.x==17 && world.spriteId==ushort.MaxValue
                && world.motion.Count==1 && world.projectile==null && world.reflectionLease==null
                && !world.reflectionMotionRestored && world.reflectionAppliedTo==null,"sprite and motion metadata before native object");
            long applied=reflectionSnapshotsApplied;
            peer.delivery=new ProjectileReflectionMessageDelivery(foreign);
            Check(HandleProjectileReflectionSnapshot(peer,displaced) && world.reflection==newer && world.spriteId==ushort.MaxValue
                && reflectionSnapshotsApplied==applied && reflectionSnapshotsRejected==rejects+4,"different projectile cannot overwrite applied state");
            peer.delivery=initial;
            Check(HandleProjectileReflectionSnapshot(peer,snap) && world.reflection==newer && reflectionSnapshotsRejected==rejects+5,
                "older installed lease cannot rewind");
            var p=new Projectile {Speed=37};
            world.projectile=p; pendingProjectiles.Remove(7); remoteProjectiles[7]=world;
            remoteProjectileIds[p]=8;
            ApplyProjectileReflectionComponents(world);
            Check(world.reflectionAppliedTo==null && p.Speed==37,"wrong object-to-id binding cannot materialize");
            remoteProjectileIds[p]=7;
            world.sequence=11;world.spriteId=123;world.position=new Vector3(45,0,0);
            ApplyProjectileReflectionComponents(world);
            Check(ReferenceEquals(world.reflectionAppliedTo,p) && !world.reflectionMotionRestored && p.Speed==37
                && world.spriteId==123 && world.position.x==45 && projectileReflectionReplicasState.reflectionReplicaMotionSkipped==1,
                "later world sample wins at materialization");
            var fresh=Record(route,7,4,12,-1);
            Check(HandleProjectileReflectionSnapshot(peer,fresh) && world.reflection==fresh && world.spriteId==123
                && world.reflectionMotionRestored && p.Speed==11 && p.specRigidbody.Velocity.x==3 && p.enabled && p.specRigidbody.enabled,
                "native recovery, negative sprite leaves current sprite intact");
            p.Speed=51;p.collidesWithPlayer=false;
            ApplyProjectileReflectionComponents(world);
            Check(p.collidesWithPlayer && p.Speed==51 && projectileReflectionReplicasState.reflectionReplicaAuthorityReasserted==1,
                "same target reasserts flags, never replays native motion");
            var adapter=new ReflectionReplicaAdapter(this);
            Check(ProjectileReflectionReplicaFlow.RefreshHostLease(world,fresh),"idle equal lease can refresh");
            world.reflectionPrediction.Phase=ClientReflectionPredictionPhase.Flying;
            world.reflectionPrediction.ExpectedLeaseVersion=fresh.Lease.Version-1UL;
            Check(!ProjectileReflectionReplicaFlow.RefreshHostLease(world,fresh),"live prediction keeps exact equal lease");
            probePendingId=7;probePendingVersion=world.reflectionPrediction.ExpectedLeaseVersion;
            int lookups=probePendingCalls;
            Check(!ProjectileReflectionReplicaFlow.SupersedesPrediction(adapter,world,fresh) && probePendingCalls==lookups+1,
                "one-step snapshot preserves exact pending reflection");
            probePendingId=8;
            Check(ProjectileReflectionReplicaFlow.SupersedesPrediction(adapter,world,fresh) && probePendingCalls==lookups+2,
                "one-step snapshot supersedes unrelated pending reflection");
            var skip=Record(route,7,6,16,1);
            Check(ProjectileReflectionReplicaFlow.SupersedesPrediction(adapter,world,skip) && probePendingCalls==lookups+2,
                "skipped lease supersedes without enumerating pending calls");
            long before=reflectionSnapshotsRejected;
            Check(ApplyProjectileReflectionSnapshot(null,route) && ApplyProjectileReflectionSnapshot(fresh,null)
                && ApplyProjectileReflectionSnapshot(fresh,route.Reverse()) && reflectionSnapshotsRejected==before+3
                && world.reflection==fresh,"missing snapshot, missing route, or inverted sender cannot change world");
        }
        public static string RunW1603() {
            var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
            a.PublicationCases();b.ReplayCases();
            return "PASS W16-03 checks="+(a.checks+b.checks)+" idle=8192/0B window="+ProjectileReflectionDeliveryChannel.Window+
                " wire="+WireProtocol.Revision+" compat="+WireProtocol.CompatibilityRevision+" C#5; Unity=stub transport=memory";
        }
    }
}
'@
$port = @'
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin : ReflectionTransportFlow.IPort<EtgMultiplayerPlugin.ReflectionTransportPeer> {
    Dictionary<int,ReflectionTransportPeer> ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Peers { get { return reflectionTransportPeers; } }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Release(ReflectionTransportPeer p, ProjectileReflectionMessageDelivery channel) { ReleaseLeaseChannel(p, channel); }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Retired() { reflectionTransportRetired++; }
    // The publication case injects memory streams. Other transport operations must never run here.
    ReflectionTransportFlow.ScopeState ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Scope { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
    ulong ReflectionTransportFlow.IPort<ReflectionTransportPeer>.NextClient { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
    ulong ReflectionTransportFlow.IPort<ReflectionTransportPeer>.NextHost { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Client { get { throw new NotSupportedException(); } }
    int ReflectionTransportFlow.IPort<ReflectionTransportPeer>.ManualPeer { get { throw new NotSupportedException(); } }
    uint ReflectionTransportFlow.IPort<ReflectionTransportPeer>.EnvelopeBinding { get { throw new NotSupportedException(); } }
    float ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Now { get { throw new NotSupportedException(); } }
    int ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Frame { get { throw new NotSupportedException(); } }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.ScopeCurrent(ReflectionTransportFlow.ScopeState scope) { throw new NotSupportedException(); }
    ReflectionTransportFlow.ScopeState ReflectionTransportFlow.IPort<ReflectionTransportPeer>.CaptureScope() { throw new NotSupportedException(); }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.IdentityCurrent(ReflectionTransportPeer p) { throw new NotSupportedException(); }
    ReflectionTransportPeer ReflectionTransportFlow.IPort<ReflectionTransportPeer>.CapturePeer(int handle) { throw new NotSupportedException(); }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Send(ReflectionTransportPeer p, byte[] packet) { throw new NotSupportedException(); }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Rejected() { throw new NotSupportedException(); }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.HasConsumer { get { throw new NotSupportedException(); } }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.ApplyPending(ReflectionTransportPeer p) { throw new NotSupportedException(); }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Dispatch(ReflectionTransportPeer p, ProjectileReflectionMessage m) { throw new NotSupportedException(); }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.RetryAndPublish(ReflectionTransportPeer p, float now, ProjectileReflectionMessageDelivery c) { throw new NotSupportedException(); }
} }
'@
$source = (@($s) + $units + @($leaseSource,$leaseProbe,$routerSource,$transportSource,$port,$edge)) -join [Environment]::NewLine
# Compile with Framework reference assemblies, emit to memory, and execute in
# PowerShell 7. This is not an EtG assembly build or a native Unity/Harmony run.
$fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($dll in 'mscorlib.dll','System.dll','System.Core.dll') {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $fw $dll))
})
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$opts))
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('DynamicallyLinkedLibrary').WithOptimizationLevel('Release')
$c = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W1603',$trees,$refs,$options)
$mem = [IO.MemoryStream]::new()
try {
    $result = $c.Emit($mem)
    if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
    $plugin = [Reflection.Assembly]::Load($mem.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
} finally { $mem.Dispose() }
$plugin::RunWatermark2130()
$plugin::RunW1603()
