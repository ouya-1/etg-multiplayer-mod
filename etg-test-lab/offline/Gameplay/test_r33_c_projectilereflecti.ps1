#requires -Version 7.0
# C# 5 offline regression. Default: compile the current tree, including the real snapshot gate.
# Optional cross-worktree diagnostic: model only R33B's one-line change, never edit src.
param([switch]$SimulateR33B,[switch]$InMemory)
function UnitPath($name) {
    $found = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -File -Recurse -Filter "EtgMultiplayer$name.cs")
    if ($found.Count -ne 1) { throw "Missing/ambiguous: $name" }
    $found[0].FullName
}
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Plain($path) {
    for ($p=Get-Item -LiteralPath $path -Force; $p;) {
        if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) {throw "Reparse point: $path"}
        if ($p.PSIsContainer) {$p=$p.Parent} else {$p=$p.Directory}
    }
}
Plain $PSCommandPath
$src=Join-Path $repo src
Plain $src
function Source($unit) {
    $path=UnitPath $unit
    Plain $path
    $path
}
function Unit($unit) {
    $text=if ($unit -ceq 'LegacyProjectiles') {
        & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $src -Domain Projectiles
    } else { [IO.File]::ReadAllText((Source $unit)) }
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) {throw "Parse failed: $unit"}
    $tree.GetRoot().Members[0]
}
function Pick($unit,[string[]]$names,[string]$owner='EtgMultiplayerPlugin') {
    $plugin=@((Unit $unit).Members | Where-Object {$_.Identifier.ValueText -ceq $owner})
    if ($plugin.Count -ne 1) {throw "Expected one $owner in $unit"}
    foreach ($name in $names) {
        $nodes=@($plugin.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if (!$nodes.Count) {throw "Missing $unit.$name"}
        foreach ($node in $nodes) {$node.ToString()}
    }
}
$dir=Join-Path ([IO.Path]::GetTempPath()) ('.r33c-'+[guid]::NewGuid().ToString('N'))
$oldTemp,$oldTmp=$env:TEMP,$env:TMP
$created=$null
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $units=foreach ($u in 'Protocol','ReliableStream','ProjectileReflectionHandoff','ProjectileReflectionDelivery',
        'ProjectileReflectionMessages','ProjectileReflectionObservation','ProjectileReflectionState','ProjectileReflectionReplicaState') {
        Source $u
    }
    # Preserve the optional diagnostic on pre-router, including pre-split, worktrees.
    $parts=@(& (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $src -Domain Projectiles -PathsOnly)
    $haveRouteFile=@($parts | Where-Object {[IO.Path]::GetFileName($_) -ceq 'EtgMultiplayerProjectileSnapshotRoute.cs'}).Count -eq 1
    $hasRouter=$haveRouteFile -and ((Unit ProjectileSnapshotRoute).Members.Identifier.ValueText -ccontains 'ProjectileSnapshotRouter')
    $replicas=Unit ProjectileReflectionReplicas
    $standalone=$replicas.Members.Count -eq 1 -and $replicas.Members[0].Identifier.ValueText -ceq 'ProjectileReflectionReplicaFlow'
    if ($standalone) {
        $snapshotUnit='ProjectileReflectionCallers'
        $flowText=$replicas.ToString()
        $adapter=[Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration((Pick $snapshotUnit ReflectionReplicaAdapter))
        $adopt=@($adapter.Members | Where-Object { $_.Identifier.ValueText -ceq 'Adopt' })
        if ($adopt.Count -ne 1) {throw 'Expected one real replica adapter adoption method'}
        $method=$adopt[0]
        $gate='return state.reflectionPrediction.Active'
        $gateSource=$flowText
    } else {
        # Older worktrees had the rejection block directly on the plugin.
        $snapshotUnit='ProjectileReflectionReplicas'
        $gate='if (state.reflectionPrediction.Active'
        $gateSource=Pick $snapshotUnit ApplyProjectileReflectionSnapshot
    }
    $snapshot=Pick $snapshotUnit ApplyProjectileReflectionSnapshot
    if ($SimulateR33B) {
        if ([regex]::Matches($gateSource,[regex]::Escape($gate)).Count -ne 1) {throw 'Expected pre-R33B gate'}
        $modeled=$gateSource.Replace($gate,$gate.Replace('.Active','.Predicting'))
        if ($standalone) { $flowText=$modeled } else { $snapshot=$modeled }
        Write-Output 'R33C SIMULATION ONLY: R33B snapshot rejection guard Active -> Predicting, in memory'
    } else { Write-Output 'R33C actual worktree' }
    # Decode allocates by design. Measure the actual abort block on its actual
    # receiver, not a reimplementation or a duplicate snapshot that skips it.
    if (!$standalone) { $method=[Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration($snapshot) }
    $guard=@($method.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.ToString().Contains('AbortClientReflectionPrediction(')
    })
    if ($guard.Count -ne 1) {throw 'Expected one snapshot rejection statement'}
    $code=@(
@'
using System;
using System.Collections.Generic;
using Probe = EtgMultiplayer.EtgMultiplayerPlugin;
using Projectile = EtgMultiplayer.EtgMultiplayerPlugin.Projectile;
'@
        if ($standalone) { $flowText }
        'namespace EtgMultiplayer {'
        ((Unit ProjectileMotion).Members | Where-Object {$_.Identifier.ValueText -ceq 'ProjectileMotionHistory'}).ToString()
        if ($hasRouter) {
            'internal static class ProjectileSnapshotRouter {'
            Pick ProjectileSnapshotRoute IsNewer ProjectileSnapshotRouter
            '}'
        }
        if ($hasRouter) {
            'internal sealed class ProjectileReplicaLifecycle {'
            (Pick ProjectileReplicaLifecycle ApplyProjectilePlayerCollision ProjectileReplicaLifecycle).Replace(
                'Port port','EtgMultiplayerPlugin.ProjectileLifecyclePort port').Replace(
                'NetworkProjectile state','EtgMultiplayerPlugin.NetworkProjectile state').Replace(
                'CollisionMask.LayerToMask(CollisionLayer.PlayerHitBox)',
                'EtgMultiplayerPlugin.CollisionMask.LayerToMask(EtgMultiplayerPlugin.CollisionLayer.PlayerHitBox)')
            '}'
        }
        'class EtgMultiplayerPlugin {'
        $types=@('RemoteProjectileCollision','RemoteProjectileExplosion','ClientReflectionPredictionPhase','ClientReflectionPredictionState','NetworkProjectile','RemoteProjectileExpirySeconds')
        if ($hasRouter) {
            Pick Projectiles $types
            # Use the fixture vector at the Unity boundary; do not replace the numeric/scratch logic.
            (Pick BeholsterCharge NetworkProjectile).Replace('UnityEngine.Vector2','Vector2')
            Pick BeholsterCharge @('ApplyProjectilePlayerCollision','projectileReplicaLifecycle')
            $port = @((Unit BeholsterCharge).Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'ProjectileLifecyclePort' })
            if ($port.Count -ne 1) { throw 'Missing real ProjectileLifecyclePort' }
            'internal struct ProjectileLifecyclePort {'
            $port[0].Members | Where-Object {
                $_.Identifier.ValueText -cin 'ProjectileLifecyclePort','AddTrackedCollisionLayerIgnoreOverride' -or
                $_.Declaration.Variables.Identifier.ValueText -ccontains 'owner'
            } | ForEach-Object ToString
            '}'
            Pick PlayerProjectileTargets IsProjectileSampleNewer
        } else {
            Pick LegacyProjectiles ($types+@('IsProjectileSampleNewer','ApplyProjectilePlayerCollision'))
        }
        Pick ProjectileReflectionNative @('NativeReflectionMetrics','nativeReflectionMetrics','ClientReflectionPending','clientReflectionPending','clientReflectionResultTrace','clientReflectionReplaying','clientReflectionReplayInProgress','ForwardClientReflectionRequest','ReflectionLeasePeer','HandleProjectileReflectionGrant','ApplyGrantedClientReflection',
            'HandleProjectileReflectionResult','RememberClientReflectionResultTrace','ForgetClientReflectionReport',
            'PruneClientReflectionReports','RetireClientReflectionExecution','BeginClientReflectionPrediction',
            'BeginClientReflectionConvergence','TickClientReflectionPrediction','HasPendingClientReflectionFor',
            'AbortClientReflectionPrediction','TriggerClientReflectionRejectGrace')
        Pick $snapshotUnit reflectionSnapshotsApplied
        $snapshot
        if ($standalone) {
            Pick ProjectileReflectionNative @('HostProjectileReflection','NativeReflectionCall','AdoptedReflectionResult')
            Pick $snapshotUnit @('reflectionReplicaComponentsRestored','ProjectileReflectionReplicasState','projectileReflectionReplicasState')
            # Keep both interfaces and every production adapter method, including Adopt.
            # Append a probe in the same struct so the hot gate's owner and "this" are real.
            $warmGate='internal void RejectionGate(NetworkProjectile state,ProjectileReflectionReplicaState snapshot){' +
                $guard[0].ToString() + '}'
            $adapter.ToString().Insert($adapter.CloseBraceToken.SpanStart-$adapter.SpanStart,$warmGate)
            'void RejectionGate(NetworkProjectile state,ProjectileReflectionReplicaState snapshot){new ReflectionReplicaAdapter(this).RejectionGate(state,snapshot);}'
            # Publisher and native materialization are outside this client-admission fixture.
            'bool HostReflectionCurrent(HostProjectileReflection entry){throw new NotSupportedException();}'
            'bool NativeReflectionQuarantined(Projectile projectile){throw new NotSupportedException();}'
            'void LeaseReplicaMaterialized(NetworkProjectile state){throw new NotSupportedException();}'
            'static void SetProjectileBlackBullet(Projectile projectile,bool black){throw new NotSupportedException();}'
        } else {
            'void RejectionGate(NetworkProjectile state,ProjectileReflectionReplicaState snapshot){'
            $guard[0].ToString()
            '}'
        }
@'
    // Unity/engine, lease discovery and in-memory transport boundaries only.
    internal struct Vector2 {
        public float x,y;
        public Vector2(float x,float y){this.x=x;this.y=y;}
        public static Vector2 zero,one=new Vector2(1,1);
        public float sqrMagnitude { get {return x*x+y*y;} }
        public Vector2 normalized { get {return this*(1f/(float)Math.Sqrt(sqrMagnitude));} }
        public static Vector2 operator +(Vector2 a,Vector2 b){return new Vector2(a.x+b.x,a.y+b.y);}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public static Vector2 operator *(Vector2 a,float b){return new Vector2(a.x*b,a.y*b);}
        public static implicit operator Vector2(Vector3 a){return new Vector2(a.x,a.y);}
    }
    internal struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
    }
    static class Mathf {
        public static float Exp(float v){return (float)Math.Exp(v);}
        public static float Min(float x,float y){return Math.Min(x,y);}
        public static float Sin(float v){return (float)Math.Sin(v);}
        public static float Cos(float v){return (float)Math.Cos(v);}
        public static int Clamp(int v,int a,int b){return Math.Max(a,Math.Min(v,b));}
        public static float Clamp(float v,float a,float b){return Math.Max(a,Math.Min(v,b));}
    }
    static class Time {public static float unscaledTime=1f,unscaledDeltaTime=0.016f;}
    internal enum CoreDamageTypes {None}
    internal class tk2dSpriteAnimationClip {}
    internal struct SourceSampleClock {}
    internal class GameActor {}
    internal class SpeculativeRigidbody {public Vector2 Velocity; public bool enabled; public void Reinitialize(){}}
    internal class Projectile {
        public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody(); public Vector3 position;
        public GameActor Owner;
        public SpeculativeRigidbody Shooter;
        public bool enabled,collidesWithEnemies,collidesWithProjectiles;
        public Vector2 Direction,LastVelocity;
        public float Speed,AdditionalScaleMultiplier;
        public Projectile transform {get{return this;}}
        public Projectile gameObject {get{return this;}}
        public T GetComponent<T>() where T:class {return null;}
        public bool collidesWithPlayer=true;
        public void UpdateCollisionMask(){}
    }
    class AgunimReflectProjectile { public AgunimReflectProjectile PlayerReflectVfx; public void SpawnAtPosition(Vector3 p){} }
    static class AkSoundEngine { public static void PostEvent(string s,Projectile p){} }
    static class ProjectileReflectionAgunimNative {
        public static bool SuppressPredictedFeedback,SuppressPredictedAudio,SuppressPredictedFriction,SuppressPredictedVfx;
        public static bool IsReflectable(Projectile p){return false;}
        public static bool TryRestoreStopped(Projectile p,ProjectileReflectionAgunimState s){throw new NotSupportedException();}
        public static float GetExpectedPlayerReflectFriction(Projectile p){return .06f;}
    }
    class Health {
        public bool IsDead,IsVulnerable=true;
        public int calls;
        public float duration;
        public void TriggerInvulnerabilityPeriod(float t){calls++;duration=t;}
    }
    class PlayerController : GameActor {public Health healthHaver=new Health();}
    class GameManager {
        public static bool HasInstance=true;
        public static GameManager Instance;
        public PlayerController PrimaryPlayer=new PlayerController();
    }
    internal enum CollisionLayer {PlayerHitBox}
    internal static class CollisionMask {public static int LayerToMask(CollisionLayer layer){return 1;}}
    void AddTrackedCollisionLayerIgnoreOverride(Projectile p,int layer){throw new Exception("unexpected persistent ignore");}
    void ApplyProjectileVisual(NetworkProjectile state){ApplyProjectilePlayerCollision(state,state.projectile);}
    Vector2 ComputePredictedReflectionVelocity(Projectile p,GameActor a,bool retarget,float speed){return Vector2.zero;}
    bool IsPredictedTileBlocked(Vector2 p){return false;}
    bool TryResolveReflectionActor(ProjectileReflectionActor identity, out GameActor actor) { actor = null; return identity.Kind == ProjectileReflectionActorKind.None; }
    bool TryResolveReflectionShooter(ProjectileReflectionActor identity, out SpeculativeRigidbody shooter) { shooter = null; return identity.Kind == ProjectileReflectionActorKind.None; }
    class Peer {public float rttMs;}
    Dictionary<int,Peer> peers;
    int manualPeer;
    class NativeReflectionDeferredCall { public bool waiting; }
    class NativeReflectionCallerScope {public bool clientDeferred=true,immediate=true;public NativeReflectionDeferredCall deferred;}
    NativeReflectionCallerScope nativeReflectionCaller=new NativeReflectionCallerScope();
    class ReflectionTransportPeer {public bool ready=true; public int handle=1; public ProjectileReflectionMessageDelivery delivery;}
    readonly Dictionary<int,ReflectionTransportPeer> reflectionTransportPeers=new Dictionary<int,ReflectionTransportPeer>();
    // Projected world tables remain local to each probe.
    Probe projectilesState { get { return this; } }
    readonly Dictionary<uint,NetworkProjectile> remoteProjectiles=new Dictionary<uint,NetworkProjectile>(),
        pendingProjectiles=new Dictionary<uint,NetworkProjectile>();
    readonly Dictionary<Projectile,uint> remoteProjectileIds=new Dictionary<Projectile,uint>();
    readonly HashSet<uint> removedProjectileIds=new HashSet<uint>();
    bool IsClient=true,hosting,sessionStarted=true;
    int mySlot=1,myFloor=1;
    Guid wireSessionId=Guid.NewGuid();
    uint LocalOriginBinding(){return 12;}
    void LeaseSnapshotChanged(NetworkProjectile state,ProjectileReflectionMessageDelivery channel){}
    bool ReflectionTransportPeerCurrent(ReflectionTransportPeer p){return p==peer;}
    bool TryDescribeReflectionActor(GameActor a,out ProjectileReflectionActor actor){
        actor=new ProjectileReflectionActor(ProjectileReflectionActorKind.Player,0,route.Local);return true;
    }
    ProjectileReflectionMessage sent;
    bool QueueProjectileReflectionMessage(int handle,ProjectileReflectionMessage message){
        if(handle!=peer.handle || !ProjectileReflectionMessageCodec.ValidRoute(message,route))return false;
        sent=message;return true;
    }
    void FlushReflectionTransportBatch(int handle,int limit){}
    void LogBoth(string text){throw new Exception(text);}
    class NativeReflectionSnapshot {public uint hash;public byte[] encoded;}
    static byte[] Frame(ProjectileReflectionLease lease) {
        return ProjectileReflectionStateCodec.Encode(lease,new ProjectileReflectionObservation {
            ScaleX=1,ScaleY=1,ScaleZ=1,PlayerCollision=true,Damage=1},null);
    }
    bool RestoreGrantedClientReflection(ClientReflectionPending pending,ProjectileReflectionGrant grant,byte[] bytes) {
        ProjectileReflectionObservation frame;ProjectileReflectionAgunimState unused;
        if(!ProjectileReflectionStateCodec.TryRead(bytes,grant.Request.ExpectedLease,out frame,out unused))return false;
        pending.projectile.position=new Vector3(frame.X,frame.Y,frame.Z);return true;
    }
    bool ExecuteGrantedClientReflection(ClientReflectionPending pending){pending.consumed=pending.bodyCompleted=true;return true;}
    NativeReflectionSnapshot CaptureGrantedClientReflection(ClientReflectionPending pending,ProjectileReflectionLease lease) {
        var bytes=Frame(lease);
        return new NativeReflectionSnapshot{encoded=bytes,hash=ProjectileReflectionObservationCodec.Hash(bytes)};
    }

    static int checks,failures;
    static void Check(bool ok,string label){checks++;if(!ok){failures++;Console.Error.WriteLine("FAIL "+label);}}
    readonly ProjectileReflectionDeliveryRoute route;
    readonly ProjectileReflectionHandoff host;
    readonly ReflectionTransportPeer peer;
    readonly NetworkProjectile world;
    readonly Health health;
    EtgMultiplayerPlugin() {
        GameManager.Instance=new GameManager();health=GameManager.Instance.PrimaryPlayer.healthHaver;
        var authority=new ProjectileReflectionParticipant(0,Guid.NewGuid(),12);
        var local=new ProjectileReflectionParticipant(1,Guid.NewGuid(),12);
        route=new ProjectileReflectionDeliveryRoute(wireSessionId,Guid.NewGuid(),authority.Incarnation,1,Guid.NewGuid(),local,authority);
        var lease=new ProjectileReflectionLease(wireSessionId,route.Branch,authority.Incarnation,1,9,1);
        host=new ProjectileReflectionHandoff(lease,authority);
        peer=reflectionTransportPeers[1]=new ReflectionTransportPeer{delivery=new ProjectileReflectionMessageDelivery(route)};
        world=remoteProjectiles[9]=new NetworkProjectile{id=9,projectile=new Projectile(),flags=2,reflectionLeaseChannel=peer.delivery,
            reflectionLease=new ProjectileReflectionLeaseLookup(9,0,ProjectileReflectionLeaseStatus.Available,lease,authority)};
        remoteProjectileIds[world.projectile]=world.id;
    }
    void Start(float offset,bool hitstop) {
        var actor=new GameActor();
        world.flags=(byte)(hitstop?0x42:2);
        world.projectile.position=new Vector3(offset,0,0);
        Check(ForwardClientReflectionRequest(world.projectile,actor,false,1,1,1,0),"forward");
        BeginClientReflectionPrediction(world,world.projectile,actor,false,1,11);
        Check(world.reflectionPrediction.Predicting && !world.projectile.collidesWithPlayer
            && world.reflectionPrediction.ExpectedLeaseVersion==host.CurrentLease.Version,"speculative contact");
    }
    ProjectileReflectionReplicaState Snapshot(ProjectileReflectionLease lease) {
        return ProjectileReflectionReplicaState.Create(lease,route.Remote,(uint)lease.Version,Frame(lease));
    }
    void Apply(ProjectileReflectionReplicaState snap) {
        Check(ApplyProjectileReflectionSnapshot(snap,route,peer.delivery) && world.reflection==snap
            && world.reflectionLease.Lease.Equals(snap.Lease),"snapshot adopted");
    }
    void Rounds(string label,float offset,bool hitstop,bool resultFirst,bool interleave=false) {
        Console.WriteLine("case="+label);
        for(ulong n=1;n<=2;n++) {
            Start(offset,hitstop);
            var request=sent.Request;
            var received=host.Receive(request,route.Local,Time.unscaledTime,true);
            Console.WriteLine("round="+n+" delivery="+request.DeliverySequence+" lease="+request.ExpectedLease.Version
                +" host="+ReceiveOutcome.Name(received.Outcome));
            ulong expectedVersion=interleave && n==2 ? 3UL : n;
            Check(request.DeliverySequence==n && request.Key.TxnId==n && request.ExpectedLease.Version==expectedVersion,"next identity");
            Check(received.Outcome==ReceiveOutcome.AcceptedInOrder && received.State!=TxnState.Aborted,"host admission");
            if(received.Outcome!=ReceiveOutcome.AcceptedInOrder)return;
            var stopped=Frame(request.ExpectedLease);
            uint released=ProjectileReflectionObservationCodec.Hash(stopped);
            ProjectileReflectionGrant grant;
            Check(host.ConfirmReleased(request,route.Remote,released,out grant),"host release");
            var grantMessage=ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Grant,request,route.Remote,
                released,0,TxnState.Unknown,sent.Invocation,stopped);
            Check(HandleProjectileReflectionGrant(peer,grantMessage) && sent.Kind==ProjectileReflectionMessageKind.Applied,"grant replay");
            bool converging=offset>=.05f;
            var prediction=world.reflectionPrediction;
            Check(!prediction.Predicting && prediction.Active==converging
                && (!converging || (prediction.Phase==ClientReflectionPredictionPhase.Converging
                    && Math.Abs(prediction.VisualOffset.x-Math.Min(2f,offset))<.00001f)),"granted visual offset");
            Check(host.ReportApplied(grant,route.Local,sent.ResultHash) && host.ResumeAuthority(grant,route.Local),"host commit");
            var result=ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Result,request,route.Remote,
                released,sent.ResultHash,TxnState.Executed,sent.Invocation,sent.StateBytes);
            var snap=ProjectileReflectionReplicaState.Create(grant.Lease,host.Holder,(uint)grant.Lease.Version,sent.StateBytes);
            if(!resultFirst)Apply(snap);
            Check(HandleProjectileReflectionResult(peer,result) && nativeReflectionMetrics.clientReflectionConfirmed==(long)n,"result confirmed");
            if(interleave && n==1) {
                // Another participant completes the next handoff before this client gets a snapshot.
                var other=new ProjectileReflectionParticipant(2,Guid.NewGuid(),14);
                var invocation=ProjectileReflectionObservationCodec.EncodeInvocation(host.CurrentLease,new ProjectileReflectionInvocation {
                    NewOwner=new ProjectileReflectionActor(ProjectileReflectionActorKind.Player,0,other),Scale=1,Damage=1});
                var next=new ProjectileReflectionRequest(host.CurrentLease,other,1,1,ProjectileReflectionObservationCodec.Hash(invocation));
                Check(host.Receive(next,other,Time.unscaledTime,true).Outcome==ReceiveOutcome.AcceptedInOrder,"other admission");
                Check(host.ConfirmReleased(next,route.Remote,snap.StateHash,out grant),"other release");
                snap=Snapshot(grant.Lease);
                Check(host.ReportApplied(grant,other,snap.StateHash) && host.ResumeAuthority(grant,other),"other commit");
            }
            if(resultFirst)Apply(snap);
            Check(world.reflectionPrediction.Phase==prediction.Phase && world.projectile.collidesWithPlayer,"retain visual phase and authority");
            Check(health.calls==0 && nativeReflectionMetrics.clientReflectionPostRejectGraceUntil==0,"no rejection grace");
            Check(clientReflectionPending.Count==1 && clientReflectionPending[0].confirmed && clientReflectionPending[0].reportTracker
                && clientReflectionPending[0].applied==null && clientReflectionPending[0].nextRequest==n,"retain confirmed delivery cursor");
            Check(!TickClientReflectionPrediction(world,world.projectile,Time.unscaledTime,0)
                && world.reflectionPrediction.VisualOffset.x==prediction.VisualOffset.x,"pause preserves offset");
            for(int i=0;i<16;i++)TickClientReflectionPrediction(world,world.projectile,Time.unscaledTime,.016f);
            Check(!world.reflectionPrediction.Active,"offset decays to idle");
        }
        RetireClientReflectionExecution(world.projectile);
        Check(clientReflectionPending.Count==0,"retire confirmed cursor on actual teardown");
    }
    void Supersession() {
        Start(.25f,false);
        var own=host.CurrentLease.Next();
        Apply(Snapshot(own));
        Check(world.reflectionPrediction.Predicting && health.calls==0 && HasPendingClientReflectionFor(9,1),"own in-flight version");
        var newer=Snapshot(own.Next());
        Apply(newer);
        Check(!world.reflectionPrediction.Active && clientReflectionPending.Count==0 && world.projectile.collidesWithPlayer
            && health.calls==1 && health.duration==.10f,"true supersession still rejects");
        Apply(newer);
        Check(health.calls==1 && reflectionSnapshotsApplied==2,"duplicate ignored");
    }
    void Warm() {
        Start(.25f,false);
        var source=world.reflectionPrediction;
        world.projectile.position=new Vector3();
        var snap=Snapshot(host.CurrentLease.Next());
        Apply(snap);
        GC.GetAllocatedBytesForCurrentThread();
        for(int pass=0;pass<2;pass++) {
            int decays=0;
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<8192;i++) {
                BeginClientReflectionConvergence(world,world.projectile,source);
                RejectionGate(world,snap);
                TickClientReflectionPrediction(world,world.projectile,Time.unscaledTime,.016f);
                float x=world.reflectionPrediction.VisualOffset.x;
                if(x>.05f && x<.25f)decays++;
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            if(pass==1) {
                Check(decays==8192,"warm convergence survives rejection gate");
                Check(bytes==0,"warm convergence allocation");
                Console.WriteLine("warm=8192 path=convergence+rejectionGate+decay decays="+decays+" allocatedBytes="+bytes);
            }
        }
    }
    static int Main() {
        Check(WireProtocol.Revision==255,"protocol");
        Check(IsProjectileSampleNewer(0,uint.MaxValue) && !IsProjectileSampleNewer(uint.MaxValue,0)
            && !IsProjectileSampleNewer(9,9),"world sequence wrap, stale predecessor and equality");
        new Probe().Rounds("result-first/flying",.25f,false,true);
        new Probe().Rounds("result-first/hitstop-boundary",.05f,true,true);
        new Probe().Rounds("snapshot-first/clamped",3f,false,false);
        new Probe().Rounds("result-first/another-player",.3f,false,true,true);
        new Probe().Rounds("below-threshold",.049f,false,true);
        new Probe().Supersession();
        new Probe().Warm();
        Console.WriteLine("R33C checks="+checks+" failures="+failures+" wire="+WireProtocol.Revision+
            " compat="+WireProtocol.CompatibilityRevision+" nativeUnityExecution=false network=false");
        return failures==0?0:1;
    }
}
}
'@
    )
    # Alternate runner for read-only worktrees. Keep the Framework csc/CLR gate available.
    if ($InMemory) {
        . (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
        $sources = @(@{Path='Probe.cs'; Text=($code -join [Environment]::NewLine)}) + @(foreach ($path in $units) {
            @{Path=$path; Text=[IO.File]::ReadAllText($path)}
        })
        $compiler=(New-TestInputIndex -VirtualSource $sources).Compilation
        $framework=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
        $refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($name in 'mscorlib','System','System.Core') {
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework "$name.dll"))
        })
        $opts=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
        $stream=[IO.MemoryStream]::new()
        try {
            $emit=$compiler.WithAssemblyName('OfflineProbe_'+[guid]::NewGuid().ToString('N')).WithReferences($refs).WithOptions($opts).Emit($stream)
            if (!$emit.Success) {throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine)}
            $rc=[Reflection.Assembly]::Load($stream.ToArray()).EntryPoint.Invoke($null,@())
            if ($rc -ne 0) {throw "In-memory probe exit $rc"}
            'C# 5 / Framework references / CoreCLR in-memory; no temporary files'
        } finally { $stream.Dispose() }
        return
    }
    $created=(New-Item -ItemType Directory -Path $dir).CreationTimeUtc
    Plain $dir
    $env:TEMP=$env:TMP=$dir
    $cs=Join-Path $dir 'Probe.cs'
    $exe=Join-Path $dir 'Probe.exe'
    $fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    [IO.File]::WriteAllText($cs,($code -join [Environment]::NewLine),[Text.UTF8Encoding]::new($true))
    Plain $cs
    & "$fx\csc.exe" /nologo /noconfig /langversion:5 /target:exe /optimize+ /codepage:65001 /nowarn:0649,0414,0169 "/r:$fx\System.dll" "/r:$fx\System.Core.dll" "/out:$exe" $cs @units
    if($LASTEXITCODE){throw "C# 5 compile failed: $LASTEXITCODE"}
    Plain $exe
    & $exe
    if($LASTEXITCODE){throw "R33C regression failed: $LASTEXITCODE"}
} finally {
    if ($null -ne $created) {
        $env:TEMP,$env:TMP=$oldTemp,$oldTmp
        Plain $dir
        if ((Get-Item -LiteralPath $dir).CreationTimeUtc -ne $created) {throw 'Scratch directory changed'}
        foreach ($file in Get-ChildItem -LiteralPath $dir -Force) {
            if ($file.PSIsContainer -or $file.Name -cnotin 'Probe.cs','Probe.exe') {throw "Unexpected scratch output: $file"}
            Plain $file.FullName
            [IO.File]::Delete($file.FullName)
        }
        [IO.Directory]::Delete($dir,$false)
    }
}
