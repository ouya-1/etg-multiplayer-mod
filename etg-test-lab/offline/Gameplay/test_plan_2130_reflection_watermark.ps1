#requires -Version 7.0
# #2130. Compile in memory. No game, Unity, files generated, sockets or wall-clock waits.
function UnitPath($name) {
    $found = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -File -Recurse -Filter "EtgMultiplayer$name.cs")
    if ($found.Count -ne 1) { throw "Missing/ambiguous: $name" }
    $found[0].FullName
}
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
foreach ($dll in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}

function Read-Unit($name) {
    $path = UnitPath $name
    $text = if ($name -eq 'Projectiles') {
        & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $src -Domain Projectiles
    } else { [IO.File]::ReadAllText($path) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Parse failed: $name" }
    $tree.GetRoot().Members[0]
}
function Pick($unit, [string[]]$names) {
    foreach ($name in $names) {
        $nodes = @($unit.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if (!$nodes.Count) { throw "Missing production member: $name" }
        foreach ($node in $nodes) { $node.ToString() }
    }
}

# Keep the protocol, handoff, state codecs, delivery and replica implementation intact.
$units = foreach ($name in 'Protocol','ReliableStream','ProjectileReflectionHandoff',
    'ProjectileReflectionDelivery','ProjectileReflectionMessages','ProjectileReflectionObservation',
    'ProjectileReflectionState','ProjectileReflectionReplicaState','ProjectileReflectionReplicas',
    'ProjectileReflectionAgunim') {
    (Read-Unit $name).ToString()
}
$native = (Read-Unit ProjectileReflectionNative).Members[0]
$world = (Read-Unit Projectiles).Members[0]
$transport = (Read-Unit PlayerChainLightningDamage).Members[0]
$transportFlow = (Read-Unit ProjectileReflectionTransport).Members[0]
$trapBridge = (Read-Unit ProjectileTrapBridge).Members[0]
$snapshotRoute = (Read-Unit ProjectileSnapshotRoute).Members[0]
$leaseUnit = Read-Unit ProjectileReflectionLeaseDiscovery
$leaseAliases = @($leaseUnit.Parent.Usings | Where-Object Alias | ForEach-Object { $_.ToString() })
$leaseText = $leaseUnit.ToString().Insert($leaseUnit.OpenBraceToken.Span.End - $leaseUnit.Span.Start,
    [Environment]::NewLine + ($leaseAliases -join [Environment]::NewLine))
$callers = (Read-Unit ProjectileReflectionCallers).Members[0]
$stack = $callers.Members | Where-Object { $_.Identifier.ValueText -ceq 'ReflectionCallerStackCore' }
$members = @(
    Pick $native @('NativeReflectionMetrics','nativeReflectionMetrics','NativeReflectionSnapshot','NativeReflectionCall','NativeReflectionQuarantine',
        'HostProjectileReflection','AdoptedReflectionResult','HostReflectionCurrent','HostReflectionObjectCurrent',
        'EnsureHostProjectileReflection','RetireHostProjectileReflection','ClearHostProjectileReflections',
        'SuspendNativeReflection','ResumeNativeReflection','NativeReflectionQuarantined',
        'FindNativeReflectionQuarantine','QuarantineNativeReflection','QuarantineUnsettledNativeReflection',
        'StopNativeReflectionObject','ReflectionHash','ReflectionReferenceHash','ReflectionFloatHash',
        'CaptureNativeReflection','CaptureNativeReflectionFrame','SetProjectileBlackBullet',
        'ApplyReflectionObservation','ReproduceGrantedClientReflection','FinishProjectileReflection',
        'FindAdoptedReflectionResult','HandleProjectileReflectionApplied')
    Pick $world @('ClientReflectionPredictionPhase','ClientReflectionPredictionState',
        'NetworkProjectile','RemoteProjectileCollision','RemoteProjectileExplosion')
    Pick (Read-Unit PlayerProjectileTargets).Members[0] @('IsProjectileSampleNewer')
    Pick $transport @('ReleaseLeaseChannel','ReflectionTransportDue','ReflectionTransportScope','ReflectionTransportPeer')
    Pick $callers @('LeaseSnapshotChanged','LeaseReplicaMaterialized','ApplyProjectileReflectionSnapshot',
        'ApplyProjectileReflectionComponents','ReflectionReplicaAdapter','ProjectileReflectionReplicasState',
        'projectileReflectionReplicasState','NoteReflectionSnapshot','RetireReflectionSnapshot',
        'PublishProjectileReflectionSnapshots','reflectionSnapshotSources','reflectionPublications','reflectionSnapshotsRejected','reflectionReplicaComponentsRestored')
    Pick $trapBridge @('LeaseSnapshotChanged','LeaseReplicaMaterialized','RetireProjectileReflectionLease',
        'QueueProjectileReflectionLeaseQueries','ApplyProjectileReflectionLeaseReply','reflectionLeaseQueries',
        'reflectionLeasePrefetch')
    Pick $trapBridge @('ReleaseLeaseChannel','ReleaseLeaseLifetime','CaptureLeaseBirth',
        'InvalidateLeaseBirth','MarkLeaseTopologyDirty','PendingReflectionLeaseQuery',
        'TierZeroProjectileLeaseFlushCore','tier0LeaseFlush','ReflectionLeases','LeaseDiscoveryClient',
        'LeaseDiscoveryLifetime','LeaseRemoteProjectiles','TryGetLeaseProjectileId','LeasePeerCurrent',
        'IsManualLeasePeer','LeaseQueriesFor','ReadLeaseObjectIdentity','ReadHostProjectileReflectionLease')
    Pick $callers @('reflectionCallerStack')
    'private sealed class ReflectionCallerStackCore {'
    Pick $stack @('nativeReflectionCaller','Clear')
    '}'
    Pick $native @(
        'ReleaseLeaseLifetime','CaptureLeaseBirth','InvalidateLeaseBirth','MarkLeaseTopologyDirty',
        'RememberClientReflectionProjection','RememberedClientReflectionProjection','ForgetClientReflectionBirth',
        'NativeReflectionSpawn','ProjectileReflectionSpawnPrefix','ProjectileReflectionSpawnObserveFinalizer',
        'ProjectileReflectionSpawnFinalizer')
)
$motion = Pick (Read-Unit ProjectileMotion) @('ProjectileMotionHistory')
# Test the actual per-entity world gate and commit statements, not a rewritten comparison.
# The packet reader, unrelated clock calibration and rendering are outside this slice.
$reader = @($snapshotRoute.Members | Where-Object { $_.Identifier.ValueText -ceq 'Receive' -and $_.ParameterList.Parameters.Count -eq 5 })
if ($reader.Count -ne 1) { throw 'Expected one ProjectileSnapshotRouter.Receive/5' }
$reader = $reader[0]
$router = 'namespace EtgMultiplayer { internal static class ProjectileSnapshotRouter { ' +
    (Pick $snapshotRoute @('IsNewer')) + ' } }'
$transportBoundary = 'namespace EtgMultiplayer { internal static class ReflectionTransportFlow { ' +
    ((Pick $transportFlow @('ScopeState','PeerState','Due')) -join [Environment]::NewLine) + ' } }'
$statements = $reader.DescendantNodes() | Where-Object { $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax] }
function Statement($pattern) {
    $match = @($statements | Where-Object { $_.ToString() -cmatch $pattern })
    if ($match.Count -ne 1) { throw "Expected one world statement: $pattern" }
    $match[0].ToString()
}
$gate = (Statement '^if \(existed && !IsNewer\(').Replace('!IsNewer(', '!ProjectileSnapshotRouter.IsNewer(')
$commit = @(
    Statement '^state\.position = position;'
    Statement '^state\.sequence = sequence;'
    Statement '^state\.lastPacket = arrivedAt;'
    Statement '^state\.motion\.Add\(position\.x,'
)
$source = @'
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using UnityEngine;
using HarmonyLib;
using PeerHandle = System.Int32;
namespace HarmonyLib {
    static class AccessTools {
        public static FieldInfo Field(Type t, string n) {
            return t.GetField(n, BindingFlags.NonPublic | BindingFlags.Instance);
        }
    }
}
namespace UnityEngine {
    static class Time { public static float unscaledTime; public static int frameCount; }
    static class Mathf { public static int Clamp(int x,int a,int b) { return Math.Max(a,Math.Min(x,b)); } }
    public struct Vector2 {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 zero, one=new Vector2(1,1);
    }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 one=new Vector3(1,1,1);
    }
}
namespace EtgMultiplayer {
    // Engine-only substitutes. Agunim capture, configuration hash and stopped restore are real.
    public class AgunimReflectProjectile {
        private int m_playerReflects;
        public int Count { get { return m_playerReflects; } set { m_playerReflects=value; } }
        public int instance;
        public int GetInstanceID() { return instance; }
        public int[] NumBounces = { 1, 2 };
        public float[] SpeedIncreases={1,2}, AnimSpeedMultipliers={2,3}, BossReflectSpreads={4},
            PlayerReflectFriction={1,2}, BossReflectFriction={2};
    }
    public class tk2dSpriteAnimator { public float OverrideTimeScale=1; }
    public class SpeculativeRigidbody {
        public bool enabled=true;
        public Vector2 Velocity;
        public void DeregisterSpecificCollisionException(SpeculativeRigidbody body) {}
    }
    public class GameActor { public SpeculativeRigidbody specRigidbody; }
    public enum CoreDamageTypes { None }
    public class Projectile {
        static int next;
        public AgunimReflectProjectile component = new AgunimReflectProjectile { instance=++next };
        public T GetComponent<T>() where T:class { return component as T; }
        public T[] GetComponents<T>() where T:class { return new T[]{GetComponent<T>()}; }
        public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody(), Shooter;
        public tk2dSpriteAnimator spriteAnimator=new tk2dSpriteAnimator();
        public GameActor Owner;
        public bool enabled=true, activeInHierarchy=true, allowSelfShooting, collidesWithPlayer,
            collidesWithEnemies, collidesWithProjectiles, IsBlackBullet;
        public Projectile gameObject {get{return this;}}
        public Projectile transform {get{return this;}}
        public Projectile baseData {get{return this;}}
        public Projectile sprite {get{return this;}}
        public object renderer = new object();
        public Vector3 position, eulerAngles, scale=Vector3.one;
        public Vector2 Direction, LastVelocity;
        public float Speed, AdditionalScaleMultiplier, damage;
        public CoreDamageTypes damageTypes;
        public int spriteId;
        public void BecomeBlackBullet(){ IsBlackBullet=true; }
        public void ReturnFromBlackBullet(){ IsBlackBullet=false; }
        public void RemoveBulletScriptControl(){}
        public void SetNewShooter(SpeculativeRigidbody body){ Shooter=body; }
        public void UpdateCollisionMask(){}
    }
    /*MOTION*/
    public partial class EtgMultiplayerPlugin {
        /*MEMBERS*/
        class NativeReflectionCallerScope {}
        class ClientReflectionPending {}
        internal struct SourceSampleClock {}
        internal class tk2dSpriteAnimationClip {}
        // The fixture owns the same per-instance world tables as the extracted state.
        EtgMultiplayerPlugin projectilesState { get { return this; } }
        static EtgMultiplayerPlugin Instance;
        int manualPeer=1, spawningRemoteProjectileReplica;
        Dictionary<int,ReflectionTransportPeer> reflectionTransportPeers=new Dictionary<int,ReflectionTransportPeer>();
        Dictionary<Projectile,uint> preparedProjectileIds=new Dictionary<Projectile,uint>();
        Dictionary<Projectile,uint> clientReflectionSeenProjects=new Dictionary<Projectile,uint>();
        static bool IsFinite(float value){return !float.IsNaN(value) && !float.IsInfinity(value);}
        void FlushReflectionTransportBatch(int target,int limit){}
        private sealed class Peer { }
        Guid wireSessionId=Guid.NewGuid(), incarnation=Guid.NewGuid(), branch=Guid.NewGuid();
        bool hosting=true, IsClient, sessionStarted=true;
        uint sessionEpoch=1, projectileSequence;
        int hostFloorCounter=1, myFloor=1, mySlot=1;
        uint LocalOriginBinding(){return 12;}
        Guid EnsureLocalIncarnation(){return incarnation;}
        Guid CurrentBranchId(){return branch;}
        object projectileReflectionLifetime=new object();
        Dictionary<Projectile,HostProjectileReflection> hostProjectileReflections=new Dictionary<Projectile,HostProjectileReflection>();
        List<NativeReflectionQuarantine> nativeReflectionQuarantines=new List<NativeReflectionQuarantine>();
        Dictionary<uint,NetworkProjectile> hostProjectiles=new Dictionary<uint,NetworkProjectile>(),
            remoteProjectiles=new Dictionary<uint,NetworkProjectile>(), pendingProjectiles=new Dictionary<uint,NetworkProjectile>();
        Dictionary<Projectile,uint> hostProjectileIds=new Dictionary<Projectile,uint>(), remoteProjectileIds=new Dictionary<Projectile,uint>();
        HashSet<uint> removedProjectileIds=new HashSet<uint>();
        void DestroyUnsettledHostReflection(Projectile p){throw new Exception("unexpected destroy");}
        void ReadHostProjectile(NetworkProjectile state){state.position=state.projectile.position;}
        void ApplyProjectileVisual(NetworkProjectile state){ApplyProjectileReflectionComponents(state);}
        bool HasPendingClientReflectionFor(uint id,ulong version){return false;}
        void AbortClientReflectionPrediction(NetworkProjectile state,string reason){throw new Exception(reason);}
        void TriggerClientReflectionRejectGrace(){}
        void LogBoth(string s){}
        bool TryDescribeReflectionActor(GameActor actor,out ProjectileReflectionActor a){a=new ProjectileReflectionActor();return actor==null;}
        bool TryDescribeReflectionShooter(SpeculativeRigidbody b,GameActor g,out ProjectileReflectionActor a){a=new ProjectileReflectionActor();return b==null;}
        bool TryResolveReflectionActor(ProjectileReflectionActor a,out GameActor g){g=null;return a.Kind==ProjectileReflectionActorKind.None;}
        bool TryResolveReflectionShooter(ProjectileReflectionActor a,out SpeculativeRigidbody b){b=null;return a.Kind==ProjectileReflectionActorKind.None;}
        bool ReflectionTransportPeerCurrent(ReflectionTransportPeer peer){return true;}
        Projectile ReflectionProjectileOf(ProjectileReflectionLease lease){return hostProjectiles[lease.ProjectileId].projectile;}
        bool SendProjectileReflectionResult(ReflectionTransportPeer peer,HostProjectileReflection entry,ProjectileReflectionMessage m){
            return FindAdoptedReflectionResult(entry,m.Request)!=null;
        }
        static bool Sample(NetworkProjectile previous,uint sequence,float x) {
            bool existed=true;
            Vector3 position=new Vector3(x,0,0);
            Vector2 velocity=Vector2.zero;
            float mappedTime=Time.unscaledTime,arrivedAt=mappedTime;
            do {
                /*GATE*/
                NetworkProjectile state=previous;
                /*COMMIT*/
                return true;
            } while(false);
            return false;
        }
        int checks;
        void Check(bool ok,string label) {
            if(!ok) throw new InvalidOperationException("FAIL #2130: "+label);
            ++checks;
        }

        ProjectileReflectionGrant Release(HostProjectileReflection e, ProjectileReflectionParticipant who, ulong serial) {
            ProjectileReflectionRequest request=new ProjectileReflectionRequest(e.authority.CurrentLease,who,serial,serial,77);
            if(who.Equals(e.local)) Check(e.endpoint.Expect(request),"local expectation");
            Check(e.authority.Receive(request,who,Time.unscaledTime,true).Outcome==ReceiveOutcome.AcceptedInOrder,"admission");
            uint stopped;
            Check(e.endpoint.TryRelease(request,delegate {
                SuspendNativeReflection(e);
                e.stopped=CaptureNativeReflection(e);
                return e.stopped.hash;
            },out stopped),"release");
            Check(!e.projectile.enabled && !e.projectile.specRigidbody.enabled,"release stops both");
            ProjectileReflectionGrant grant;
            Check(e.authority.ConfirmReleased(request,e.local,stopped,out grant),"confirmed release");
            return grant;
        }

        ProjectileReflectionReplicaState NextSnapshot(ProjectileReflectionReplicaState previous,
            ProjectileReflectionParticipant holder) {
            ProjectileReflectionObservation observation;
            ProjectileReflectionAgunimState agunim;
            Check(previous.TryRead(out observation,out agunim),"decode previous snapshot");
            ProjectileReflectionLease lease=previous.Lease.Next();
            return ProjectileReflectionReplicaState.Create(lease,holder,previous.WorldSequence,
                ProjectileReflectionStateCodec.Encode(lease,observation,agunim));
        }
        void RunCase(float now,int frame) {
            Instance=this;
            Time.unscaledTime=now;
            Time.frameCount=frame;
            const uint max=uint.MaxValue;
            Check(IsProjectileSampleNewer(0,max) && IsProjectileSampleNewer(1,max-1)
                && !IsProjectileSampleNewer(max,0) && !IsProjectileSampleNewer(0,0)
                && !IsProjectileSampleNewer(0x80000000u,0),"uint serial arithmetic");
            Check(IsProjectileSampleNewer(65536,65535) && !IsProjectileSampleNewer(0,65535),"world sequence is not 16-bit");

            Projectile host=new Projectile();
            NetworkProjectile world=new NetworkProjectile { id=9,projectile=host };
            hostProjectileIds.Add(host,9);
            hostProjectiles.Add(9,world);
            ProjectileReflectionParticipant local=new ProjectileReflectionParticipant(0,incarnation,12);
            ProjectileReflectionParticipant remote=new ProjectileReflectionParticipant(1,Guid.NewGuid(),12);
            ProjectileReflectionDeliveryRoute route=new ProjectileReflectionDeliveryRoute(
                wireSessionId,branch,incarnation,1,Guid.NewGuid(),local,remote);
            ProjectileReflectionLeaseLookup query=ProjectileReflectionMessageCodec.CreateLeaseQuery(9,1).Lookup;
            Check(ReadHostProjectileReflectionLease(query,route).Lookup.Status==ProjectileReflectionLeaseStatus.Available,"host discovery");
            HostProjectileReflection stale=hostProjectileReflections[host];
            Check(ReferenceEquals(EnsureHostProjectileReflection(host),stale),"host cache hit");
            sessionEpoch++;
            Check(ReadHostProjectileReflectionLease(query,route).Lookup.Status==ProjectileReflectionLeaseStatus.Unavailable
                && ReferenceEquals(hostProjectileReflections[host],stale),"stale lookup has no side effects");
            HostProjectileReflection e=EnsureHostProjectileReflection(host);
            Check(!HostReflectionCurrent(stale) && HostReflectionCurrent(e) && !stale.endpoint.CanSimulate
                && stale.authority.Phase==ProjectileReflectionPhase.Retired,"stale eviction");
            QuarantineNativeReflection(stale);
            Check(host.enabled && host.specRigidbody.enabled && !NativeReflectionQuarantined(host),"late completion isolated");

            // First a local completion, then remote adoptions across wrap. No native game callback runs.
            projectileSequence=max-1;
            ProjectileReflectionGrant first=Release(e,local,1);
            Check(e.endpoint.TryBeginExecution(first),"begin local");
            ResumeNativeReflection(e);
            host.position=new Vector3(3,0,0);
            NativeReflectionCall call=new NativeReflectionCall {entry=e,grant=first};
            FinishProjectileReflection(call,true);
            Check(e.appliedWorldSequence==max-1 && nativeReflectionMetrics.nativeReflectionApplied==1,"local post-state stamp");
            projectileSequence=max;
            FinishProjectileReflection(call,true);
            Check(e.appliedWorldSequence==max-1,"idempotent finish");

            ReflectionTransportPeer peer=new ReflectionTransportPeer {handle=1, ready=true, delivery=new ProjectileReflectionMessageDelivery(route)};
            ProjectileReflectionMessage oldest=null,last=null;
            for(ulong i=1;i<=(ulong)ProjectileReflectionDeliveryChannel.Window+1;i++) {
                ProjectileReflectionGrant grant=Release(e,remote,i);
                ProjectileReflectionObservation observation=new ProjectileReflectionObservation {
                    X=7+(float)i, VelocityX=8, Speed=11, DirectionX=1, LastVelocityX=4,
                    Damage=17, EnemyCollision=true, Black=true, ScaleX=1, ScaleY=1, ScaleZ=1
                };
                ProjectileReflectionAgunimState component=new ProjectileReflectionAgunimState(2,3,e.stopped.agunim.ConfigurationHash);
                byte[] bytes=ProjectileReflectionStateCodec.Encode(grant.Lease,observation,component);
                uint hash=ProjectileReflectionObservationCodec.Hash(bytes);
                last=new ProjectileReflectionMessage(ProjectileReflectionMessageKind.Applied,grant.Request,
                    local,grant.ReleasedStateHash,hash,TxnState.Executed,new byte[0],bytes);
                if(i==1) {
                    oldest=last;
                    Check(!ReproduceGrantedClientReflection(e,grant,bytes,hash^1u) && host.position.x==3,"bad hash rejected");
                }
                projectileSequence=i==1 ? max : 0u;
                Check(HandleProjectileReflectionApplied(peer,last),"adoption");
                Check(e.appliedWorldSequence==projectileSequence && world.position.x==observation.X
                    && host.component.Count==2 && host.spriteAnimator.OverrideTimeScale==3
                    && host.enabled && host.specRigidbody.enabled,"adopted stamp and restore");
                if(i==2) {
                    Check(FindAdoptedReflectionResult(e,oldest.Request).hash==oldest.ResultHash
                        && oldest.ResultHash!=last.ResultHash,"retry bound to original delivery");
                }
            }
            Check(e.adopted.Count==ProjectileReflectionDeliveryChannel.Window
                && FindAdoptedReflectionResult(e,oldest.Request)==null && FindAdoptedReflectionResult(e,last.Request)!=null,
                "bounded result eviction");
            Check(!HandleProjectileReflectionApplied(peer,oldest) && e.applied.hash==last.ResultHash,"evicted report isolated");
            Dictionary<uint,ulong> published=new Dictionary<uint,ulong>();
            PublishProjectileReflectionSnapshots(peer.delivery,published);
            PublishProjectileReflectionSnapshots(peer.delivery,published);
            Check(peer.delivery.OutboxCount==1 && published[9]==e.authority.CurrentLease.Version,"publish once per lease");
            ProjectileReflectionMessageDelivery receiver=new ProjectileReflectionMessageDelivery(route.Reverse());
            peer.delivery.Flush(now,delegate(byte[] packet) {
                byte[] ack;
                return receiver.Receive(packet,local,out ack);
            },1);
            ulong seq;
            ProjectileReflectionMessage delivered;
            Check(receiver.TryPeek(out seq,out delivered) && delivered.Snapshot.WorldSequence==0,"published watermark");
            ProjectileReflectionReplicaState snap=delivered.Snapshot;
            RetireHostProjectileReflection(host);
            Check(hostProjectileReflections.Count==0 && !e.endpoint.CanSimulate && !HostReflectionCurrent(e),"host retirement");
            HostProjectileReflection reborn=EnsureHostProjectileReflection(host);
            Check(reborn.applied==null && reborn.adopted.Count==0 && reborn.authority.CurrentLease.Version==1,"clean binding");
            ClearHostProjectileReflections();
            Check(!HostReflectionCurrent(reborn) && hostProjectileReflections.Count==0,"lifetime clear");

            hosting=false; IsClient=true;
            Projectile p=new Projectile();
            p.specRigidbody.enabled=false;
            NetworkProjectile state=new NetworkProjectile { id=9, projectile=p,sequence=max,committedFrame=frame };
            state.motion.Add(-1,0,0,now-1,max);
            remoteProjectiles.Add(9,state);
            remoteProjectileIds.Add(p,9);
            Check(ApplyProjectileReflectionSnapshot(snap,receiver.Route,receiver),"apply");
            Check(state.sequence==0 && state.position.x==host.position.x && state.motion.Count==1
                && state.motion.NewestTime==now && state.lastPacket==now,"pre-reflection history replaced");
            Check(state.reflectionMotionRestored && state.reflectionComponentsRestored && p.Speed==11
                && p.specRigidbody.Velocity.x==8 && p.collidesWithEnemies && p.IsBlackBullet
                && p.component.Count==2 && p.spriteAnimator.OverrideTimeScale==3 && p.enabled
                && !p.specRigidbody.enabled,"replica restoration preserves enabled bits");
            Check(!Sample(state,max,-1) && !Sample(state,0,-2) && state.position.x==host.position.x,"reject pre and equal");
            p.collidesWithEnemies=false;
            p.Speed=99;
            ApplyProjectileReflectionComponents(state);
            Check(p.collidesWithEnemies && p.Speed==99 && reflectionReplicaComponentsRestored==1,"flags reasserted only");
            Check(Sample(state,1,31) && state.sequence==1 && state.motion.coalescedArrivals==1,"newer same-frame sample");
            Time.frameCount++; Time.unscaledTime+=1;
            p.collidesWithEnemies=false;
            ApplyProjectileReflectionComponents(state);
            Check(!p.collidesWithEnemies && Sample(state,2,32) && !Sample(state,1,-3)
                && state.sequence==2 && state.position.x==32,"monotone, newer world wins");
            Check(ApplyProjectileReflectionSnapshot(snap,receiver.Route) && state.sequence==2
                && reflectionSnapshotsApplied==1,"duplicate snapshot cannot rewind");

            ReflectionTransportPeer link=new ReflectionTransportPeer {handle=1, ready=true, delivery=receiver};
            reflectionTransportPeers.Add(manualPeer,link);
            RememberClientReflectionProjection(p,9);
            ProjectileReflectionReplicaState away=NextSnapshot(snap,receiver.Route.Local);
            Check(ApplyProjectileReflectionSnapshot(away,receiver.Route,receiver),"nonhost advance");
            Time.unscaledTime+=0.5f;
            QueueProjectileReflectionLeaseQueries(link,Time.unscaledTime);
            Check(link.leaseQueries.Count==1,"superseded lease not rediscovered");
            ProjectileReflectionReplicaState home=NextSnapshot(away,receiver.Route.Remote);
            Check(ApplyProjectileReflectionSnapshot(home,receiver.Route,receiver)
                && link.leaseQueries.Count==1 && state.reflectionLease.Lease.Equals(home.Lease),
                "snapshot manufactured pending capacity");
            ProjectileReflectionLeaseLookup busy=ProjectileReflectionMessageCodec.CreateLeaseReply(
                link.leaseQueries[9].query,ProjectileReflectionLeaseStatus.Busy,default(ProjectileReflectionLease),
                default(ProjectileReflectionParticipant)).Lookup;
            Check(ApplyProjectileReflectionLeaseReply(link,busy),"busy after snapshot");
            Time.unscaledTime+=0.5f;
            QueueProjectileReflectionLeaseQueries(link,Time.unscaledTime);
            Check(link.leaseQueries.Count==0 && ReflectionLeases.FixtureIdle(9),
                "known snapshot leaked ready work");
            long applied=reflectionSnapshotsApplied;
            Check(ApplyProjectileReflectionSnapshot(home,receiver.Route,receiver)
                && ApplyProjectileReflectionSnapshot(away,receiver.Route,receiver)
                && applied==reflectionSnapshotsApplied && state.reflection==home,"duplicate or older snapshot");
            Check(ApplyProjectileReflectionSnapshot(NextSnapshot(home,receiver.Route.Local),receiver.Route,receiver),
                "new holder");
            QueueProjectileReflectionLeaseQueries(link,Time.unscaledTime);
            Check(link.leaseQueries.Count==1,"non-host supersession must invalidate known lease");
            object oldNode=ReflectionLeases.FixtureBinding(9);
            RetireProjectileReflectionLease(p);
            ReflectionLeases.FixtureCheckDetached(oldNode, Check);
            Check(state.reflectionLeaseRetired && link.leaseQueries.Count==0 && reflectionLeaseExpired==0,
                "retire before pool reset");

            // Late materialization: metadata arrives before the replica; motion may move on meanwhile.
            remoteProjectiles.Clear(); remoteProjectileIds.Clear();
            state.ResetForPool();
            Check(state.reflection==null && state.reflectionObservation==null && state.reflectionAgunim==null
                && state.reflectionLease==null && state.reflectionLeaseProjectile==null && state.reflectionLeaseChannel==null
                && !state.reflectionComponentsRestored && !state.reflectionMotionRestored && state.reflectionAppliedTo==null
                && state.projectile==null && state.sequence==0 && state.motion.Count==0 && state.committedFrame==-1,"pool reset");
            state.id=9; state.sequence=max;
            pendingProjectiles.Add(9,state);
            Check(ApplyProjectileReflectionSnapshot(snap,receiver.Route) && Sample(state,1,35),"advance while pending");
            QueueProjectileReflectionLeaseQueries(link,Time.unscaledTime);
            Check(!ReflectionLeases.FixtureContains(9),"pending-only registration");
            pendingProjectiles.Clear();
            p=new Projectile { Speed=81 };
            state.projectile=p;
            remoteProjectiles.Add(9,state);
            ApplyProjectileReflectionComponents(state);
            QueueProjectileReflectionLeaseQueries(link,Time.unscaledTime);
            Check(state.reflectionAppliedTo==null && p.component.Count==0 && !ReflectionLeases.FixtureContains(9),
                "unregistered object isolated");
            remoteProjectileIds.Add(p,9);
            RememberClientReflectionProjection(p,9);
            QueueProjectileReflectionLeaseQueries(link,Time.unscaledTime);
            ApplyProjectileReflectionComponents(state);
            Check(state.reflectionComponentsRestored && !state.reflectionMotionRestored && p.component.Count==2
                && p.Speed==81 && state.position.x==35 && state.sequence==1,"materialization rechecks stamp");
            oldNode=ReflectionLeases.FixtureBinding(9);
            ulong priorBirth=ReflectionLeases.FixtureBirth(oldNode);
            object witness=null;
            ProjectileReflectionSpawnPrefix(p,true,ref witness);
            ProjectileReflectionSpawnObserveFinalizer(new Exception("spawn failed"),witness,true);
            ProjectileReflectionSpawnFinalizer(p,null,witness,true);
            Check(ReflectionLeases.FixtureBinding(9)==oldNode,"failed birth cleared identity");
            ProjectileReflectionSpawnPrefix(p,true,ref witness);
            ProjectileReflectionSpawnFinalizer(p,null,witness,true);
            ReflectionLeases.FixtureCheckDetached(oldNode, Check);
            RememberClientReflectionProjection(p,9);
            QueueProjectileReflectionLeaseQueries(link,Time.unscaledTime);
            Check(ReflectionLeases.FixtureBirth(ReflectionLeases.FixtureBinding(9))!=priorBirth,"same triple reused birth");
            oldNode=ReflectionLeases.FixtureBinding(9);
            remoteProjectileIds.Remove(p);
            RetireProjectileReflectionLease(p);
            ReflectionLeases.FixtureCheckDetached(oldNode, Check);
            remoteProjectiles.Remove(9);
            state.ResetForPool();
            state.id=10; state.projectile=p;
            remoteProjectiles[10]=state; remoteProjectileIds[p]=10;
            RememberClientReflectionProjection(p,10);
            QueueProjectileReflectionLeaseQueries(link,Time.unscaledTime);
            Check(ReflectionLeases.FixtureContains(10) && !ReflectionLeases.FixtureContains(9),"same object new ID");
            oldNode=ReflectionLeases.FixtureBinding(10);
            nativeReflectionQuarantines.Add(new NativeReflectionQuarantine { projectile=new WeakReference(p), projectileEnabled=true });
            InvalidateLeaseBirth(p,null);
            ReflectionLeases.FixtureCheckDetached(oldNode, Check);
            ProjectileReflectionSpawnPrefix(p,true,ref witness);
            ProjectileReflectionSpawnObserveFinalizer(null,witness,false);
            ProjectileReflectionSpawnFinalizer(p,null,witness,false);
            QueueProjectileReflectionLeaseQueries(link,Time.unscaledTime);
            Check(!ReflectionLeases.FixtureContains(10) && NativeReflectionQuarantined(p),"skipped birth escaped quarantine");
            ProjectileReflectionSpawnPrefix(p,true,ref witness);
            ProjectileReflectionSpawnFinalizer(p,null,witness,true);
            RetireProjectileReflectionLease(p);
            remoteProjectiles.Remove(10);
            remoteProjectiles[9]=state; remoteProjectileIds[p]=9;
            state.ResetForPool();
            p.enabled=p.specRigidbody.enabled=true;
            state.id=9; state.projectile=p; state.sequence=1; state.position=new Vector3(44,0,0);
            Check(ApplyProjectileReflectionSnapshot(snap,receiver.Route) && state.sequence==1
                && state.position.x==44 && !state.reflectionMotionRestored,"snapshot older than existing sample");
            Check(!ProjectileReflectionAgunimNative.TryRestoreStopped(p,state.reflectionAgunim),"running restore rejected");
            p.enabled=p.specRigidbody.enabled=false;
            p.component.Count=0;
            Check(!ProjectileReflectionAgunimNative.TryRestoreStopped(p,new ProjectileReflectionAgunimState(3,4,
                state.reflectionAgunim.ConfigurationHash)) && p.component.Count==0,"out of range restore rejected");
            // Unity can reuse an integer ID after a component dies; a replacement must prove its own tuning.
            p.component=new AgunimReflectProjectile {instance=p.component.instance,NumBounces=new int[]{99}};
            Check(!ProjectileReflectionAgunimNative.TryRestoreStopped(p,state.reflectionAgunim) && p.component.Count==0,
                "recycled component ID cannot inherit stale configuration");
        }
        public static string RunWatermark2130() {
            ProjectileReflectionAgunimNative.ClearConfigCache();
            EtgMultiplayerPlugin a=new EtgMultiplayerPlugin(),b=new EtgMultiplayerPlugin();
            a.RunCase(0,0);
            b.RunCase(812.5f,7000);
            return "PASS #2130 checks="+(a.checks+b.checks)+" clocks=2 cache wrap pre post restore frame; Unity=stub network=memory";
        }
    }
}
'@
$source = $source.Replace('/*MOTION*/',$motion).Replace('/*MEMBERS*/',($members -join [Environment]::NewLine))
$source = $source.Replace('/*GATE*/',$gate).Replace('/*COMMIT*/',($commit -join [Environment]::NewLine))
$leaseProbe = @"
namespace EtgMultiplayer { internal sealed partial class ReflectionLeaseDiscoveryFlow {
    // The offline witness reads the same private node, never a parallel lease table.
    internal object FixtureBinding(uint id) { return leaseDiscovery.byId[id]; }
    internal bool FixtureIdle(uint id) { return leaseDiscovery.byId[id].lane == LeaseLane.None; }
    internal bool FixtureContains(uint id) { return leaseDiscovery.byId.ContainsKey(id); }
    internal ulong FixtureBirth(object node) { return ((LeaseNode)node).birth; }
    internal void FixtureCheckDetached(object node, Action<bool,string> Check) {
        LeaseNode old = (LeaseNode)node;

            Check(old.rank==-1 && old.slot==-1 && old.projectile==null && old.world==null && old.lane==LeaseLane.None
                && old.next==null && old.prev==null && old.demandIndex==-1 && old.retryIndex==-1 && old.futureIndex==-1
                && old.birth==0 && old.epoch==0 && old.attemptAt==0 && old.demandUntil==0,"detached binding");
    }
} }
"@
$source += [Environment]::NewLine + (($units + $router + $transportBoundary + $leaseText + $leaseProbe) -join [Environment]::NewLine)
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunWatermark2130()
