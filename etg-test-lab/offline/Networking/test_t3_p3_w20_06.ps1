#requires -Version 7
# #3065: compile the pre-extraction and candidate with their actual C# 5 declarations.
# Local read-only git objects, Roslyn memory streams, native object/flush doubles; no game or sockets.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$base = '482c1432bffd7eaccc80d90e00412cb94ef2818b'
$combat = 'src/Gameplay/Combat/'
$flowPath = $combat + 'EtgMultiplayerProjectileReflectionLeaseDiscovery.cs'
$hostPath = $combat + 'EtgMultiplayerProjectileTrapBridge.cs'
function Read-Here([string]$p) { [IO.File]::ReadAllText((Join-Path $root $p)) }
function Read-Base([string]$p) {
    $lines = & git --no-lazy-fetch -C $root show ($base + ':' + $p)
    if ($LASTEXITCODE) { throw "Cannot read local baseline $p" }
    $lines -join [char]10
}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Tree([string]$source) {
    $t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$parse)
    $bad = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($bad.Count) { throw ($bad -join [Environment]::NewLine) }
    $t
}
function Pick($scope,[string[]]$names) {
    foreach ($n in $names) {
        $hits = @($scope.Members | Where-Object {
            $_.Identifier.ValueText -ceq $n -or $_.Declaration.Variables.Identifier.ValueText -ccontains $n
        })
        if ($hits.Count -ne 1) { throw "Expected exactly one $n, got $($hits.Count)" }
        $hits[0].ToString()
    }
}
function Combat-Unit([string]$name) {
    (Tree (Read-Here ($combat + 'EtgMultiplayer' + $name + '.cs'))).GetRoot().Members[0]
}
$old = Read-Base $flowPath
$flow = Read-Here $flowPath
$currentTree = (Tree $flow).GetRoot()
$domain = $currentTree.Members[0].Members[0]
if ($currentTree.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or $domain.Identifier.ValueText -cne 'ReflectionLeaseDiscoveryFlow' -or
    !($domain.Modifiers.ValueText -ccontains 'internal') -or !($domain.Modifiers.ValueText -ccontains 'sealed') -or $flow -match 'partial\s+class\s+EtgMultiplayerPlugin') { throw 'Expected a standalone sealed discovery flow.' }
$hb = (Tree (Read-Base $hostPath)).GetRoot()
$hc = (Tree (Read-Here $hostPath)).GetRoot()
if (($hb.Usings.ToString() -replace '\r','') -cne ($hc.Usings.ToString() -replace '\r','')) { throw 'TrapBridge imports or aliases changed' }
$b = $hb.Members[0].Members[0]
$c = $hc.Members[0].Members[0]
foreach ($m in $b.Members) {
    $expected = ($m.ToString() -replace '\r','')
    $matches = @($c.Members | Where-Object { ($_.ToString() -replace '\r','') -ceq $expected })
    if ($matches.Count -ne 1) { throw "Pre-existing TrapBridge member changed: $($m.Identifier)" }
}
$oldMembers = @($b.Members | ForEach-Object { $_.ToString() -replace '\r','' })
$bridges = @($c.Members | Where-Object { $oldMembers -cnotcontains ($_.ToString() -replace '\r','') } | ForEach-Object ToString)
$hostUnit = $hc.Usings.ToString() + [Environment]::NewLine + 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + [Environment]::NewLine + ($bridges -join [Environment]::NewLine) + [Environment]::NewLine + '}}'

# Shared dependencies use the actual peer base/concrete subclass, network fields, partial declaration
# sites, codec, delivery queue and lease key. Native physics and the external send are stand-ins.
$fixture = (Tree (Read-Here 'etg-test-lab/offline/Gameplay/ProjectileReflectionLeaseDiscoveryTests.cs')).GetRoot()
$fixns = $fixture.Members[1]
$fixplug = @($fixns.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })[0]
$native = (Combat-Unit 'ProjectileReflectionNative').Members[0]
$transport = (Tree (Read-Here 'src/Networking/EtgMultiplayerProjectileReflectionTransport.cs')).GetRoot().Members[0].Members[0]
$peerHost = (Tree (Read-Here 'src/Gameplay/ItemsAndOther/Items/EtgMultiplayerPlayerChainLightningDamage.cs')).GetRoot().Members[0].Members[0]
$projectilePlugin = (Combat-Unit 'Projectiles').Members[0]
$net = @($projectilePlugin.Members | Where-Object { $_.Identifier.ValueText -ceq 'NetworkProjectile' -and $_.Members.Declaration.Variables.Identifier.ValueText -ccontains 'reflectionLease' })[0]
if (!$net) { throw 'Missing production NetworkProjectile lease fields' }
$decls = @(
    'using System; using System.Collections.Generic; using System.IO; using System.Net; using UnityEngine;'
    $fixture.Members[0].ToString()
    'namespace HarmonyLib { class W2006UnusedNamespace { } } namespace UnityEngine { public class GameObject { } }'
    'public class BasicBeamController {} public class AIBeamShooter {} public class AIActor {}'
    'namespace EtgMultiplayer {'
    Pick $fixns @('WireProtocol','EnvelopeCodec','TransactionDomains','TransactionKey','TxnState','ProjectileReflectionPhase','AgunimReflectProjectile','Body','Projectile','ProjectileReflectionTransportWire')
    Pick ((Tree (Read-Here 'src/Networking/EtgMultiplayerTransport.cs')).GetRoot().Members[0]) @('PeerHandle')
    Pick (Combat-Unit 'ProjectileReflectionHandoff') @('ProjectileReflectionParticipant','ProjectileReflectionLease','ProjectileReflectionRequest','ProjectileReflectionGrant')
    'internal static class ReflectionTransportFlow {'
    Pick $transport @('ScopeState','PeerState','Due')
    '} internal static class ProjectileReflectionAgunimNative {'
    Pick (Combat-Unit 'ProjectileReflectionAgunim').Members[0] @('IsReflectable')
    '} internal static class EnemyBeamHoldController {'
    'internal const int EnemyBeamHoldMaxViews=4; internal const string EnemyBeamHoldGuid="beam";'
    'internal static bool SampleEnemyBeamHoldActive(string guid, AIActor actor, ref AIBeamShooter[] shooters){return false;}'
    'internal static void TickEnemyBeamHolds(EtgMultiplayerPlugin p,float dt){} internal static void ClearEnemyBeamHolds(EtgMultiplayerPlugin p){}'
    'internal static void NoteRemoteProjectile(EtgMultiplayerPlugin p, EtgMultiplayerPlugin.NetworkProjectile n,Projectile f){} internal static void TryEnrollEnemyBeamHold(EtgMultiplayerPlugin p,int id,AIActor a){}'
    '} public partial class EtgMultiplayerPlugin {'
    Pick $fixplug @('FixtureProjectileMaps','projectilesState','HostProjectileReflection','hostProjectileReflections','EnsureHostProjectileReflection','HostReflectionCurrent')
    Pick $native @('NativeReflectionSpawn','NativeReflectionQuarantine','CaptureLeaseBirth','InvalidateLeaseBirth','MarkLeaseTopologyDirty','ReleaseLeaseLifetime')
    Pick (Combat-Unit 'ProjectileReflectionCallers').Members[0] @('LeaseSnapshotChanged','LeaseReplicaMaterialized')
    Pick $peerHost @('ReflectionTransportScope','ReflectionTransportPeer','ReleaseLeaseChannel','ReflectionTransportDue')
    'internal sealed partial class NetworkProjectile {'
    Pick $net @('id','projectile','reflection','reflectionLease','reflectionLeaseChannel','reflectionLeaseProjectile','reflectionLeaseAttemptAt','reflectionLeaseRetired','reflectionLeaseNativeSource','reflectionLeaseDemandUntil')
    '} } }'
) -join [Environment]::NewLine

$fixtureCases = @'
using System;
using System.Collections.Generic;
using UnityEngine;
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    private sealed class Peer {}
    private sealed class EnemyState { internal string guid; internal AIActor actor; internal AIBeamShooter[] hostBeamHoldShooters; internal bool beamHoldActive; internal float lastPacket; }
    private readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    private const float EnemySnapshotTimeout=2f;
    private static void LogBoth(string line) {}
    private bool IsClient=true, hosting, sessionStarted=true;
    private int hostFloorCounter=1, spawningRemoteProjectileReplica;
    private readonly object projectileReflectionLifetime=new object();
    private readonly Dictionary<PeerHandle,ReflectionTransportPeer> reflectionTransportPeers=new Dictionary<PeerHandle,ReflectionTransportPeer>();
    private readonly PeerHandle manualPeer=new PeerHandle {id=7};
    private readonly ReflectionTransportPeer peer=new ReflectionTransportPeer();
    private static readonly Guid wireSessionId=Guid.NewGuid(), branch=Guid.NewGuid();
    private static readonly ProjectileReflectionParticipant authority=new ProjectileReflectionParticipant(0,Guid.NewGuid(),11);
    private static readonly ProjectileReflectionParticipant client=new ProjectileReflectionParticipant(1,Guid.NewGuid(),12);
    private int sends, checks;
    private static Guid CurrentBranchId(){return branch;}
    private static Guid EnsureLocalIncarnation(){return authority.Incarnation;}
    private static uint LocalOriginBinding(){return client.ConnectionGeneration;}
    private static bool NativeReflectionQuarantined(Projectile p){return false;}
    private static bool IsFinite(float n){return !float.IsNaN(n) && !float.IsInfinity(n);}
    private bool ReflectionTransportPeerCurrent(ReflectionTransportPeer p){return ReferenceEquals(p,peer) && !peer.closed && sessionStarted;}
    private void Check(bool ok,string name){if(!ok)throw new Exception("W20-06: "+name); checks++;}
    private int FlushReflectionTransportBatch(PeerHandle handle,int max) {
        Check(max==4 && handle.Equals(manualPeer) && peer.leaseQueries.Count>0 && reflectionLeaseQueries>0,"flush only after commit");
        sends++; return 1;
    }
    private static EtgMultiplayerPlugin Fixture(){
        Time.unscaledTime=0f;
        EtgMultiplayerPlugin p=new EtgMultiplayerPlugin();
        p.peer.handle=p.manualPeer; p.peer.ready=true;
        p.peer.delivery=new ProjectileReflectionMessageDelivery(new ProjectileReflectionDeliveryRoute(
            wireSessionId,branch,authority.Incarnation,1,Guid.NewGuid(),client,authority));
        p.reflectionTransportPeers.Add(p.manualPeer,p.peer);
        return p;
    }
    private NetworkProjectile Add(uint id,bool urgent) {
        Projectile native=new Projectile {identity=(int)id,native=urgent ? new AgunimReflectProjectile() : null};
        NetworkProjectile n=new NetworkProjectile {id=id,projectile=native};
        projectilesState.remoteProjectiles.Add(id,n); projectilesState.remoteProjectileIds.Add(native,id);
        MarkLeaseTopologyDirty(id,native); return n;
    }
    private ProjectileReflectionMessage Reply(PendingReflectionLeaseQuery p){
        return ProjectileReflectionMessageCodec.CreateLeaseReply(p.query,ProjectileReflectionLeaseStatus.Available,
            new ProjectileReflectionLease(wireSessionId,branch,authority.Incarnation,1,p.query.ProjectileId,1),authority);
    }
    private void Birth(){
        NetworkProjectile n=Add(7,true); bool nested=deferTier0LeaseFlush; deferTier0LeaseFlush=true;
        TryEnqueueImmediateTier0LeaseQuery(n);
        PendingReflectionLeaseQuery old=peer.leaseQueries[7];
        TryEnqueueImmediateTier0LeaseQuery(n);
        Check(peer.nextLeaseQuery==1 && reflectionLeaseQueries==1 && peer.leaseQueries.Count==1 && sends==0,"duplicate/deferred");
        Check(ReferenceEquals(tier0LeaseFlush.CaptureAfterCommit(),peer),"capture queued peer");
        tier0LeaseFlush.LeaveBirthBatch(true);
        Check(ReferenceEquals(tier0LeaseFlush.CaptureAfterCommit(),peer),"nested leave retains");
        deferTier0LeaseFlush=nested; tier0LeaseFlush.LeaveBirthBatch(nested);
        Check(tier0LeaseFlush.CaptureAfterCommit()==null,"outer leave clears");
        FlushReflectionTransportBatch(peer.handle,4);
        spawningRemoteProjectileReplica=1;
        NativeReflectionSpawn birth=new NativeReflectionSpawn {projectile=n.projectile};
        CaptureLeaseBirth(birth);
        Check(birth.remoteReplica && birth.leaseNode!=null && birth.leaseId==7 && ReferenceEquals(birth.leaseWorld,n),"exact birth witness");
        RetireProjectileReflectionLease(n.projectile);
        Check(n.reflectionLeaseRetired && peer.leaseQueries.Count==0 && reflectionLeaseExpired==0,"retire without expiry");
        InvalidateLeaseBirth(n.projectile,birth); TryEnqueueImmediateTier0LeaseQuery(n);
        PendingReflectionLeaseQuery fresh=peer.leaseQueries[7];
        Check(fresh.birth!=old.birth && fresh.epoch==old.epoch && fresh.query.Nonce==2,"same object and id, new birth");
        InvalidateLeaseBirth(n.projectile,birth);
        Check(ReferenceEquals(peer.leaseQueries[7],fresh),"delayed old finalizer leaves new birth");
        Check(HandleProjectileReflectionLeaseLookup(peer,Reply(old)) && n.reflectionLease==null &&
            ReferenceEquals(peer.leaseQueries[7],fresh) && reflectionLeaseRejected==1,"late reply cannot bind same reused object");
        Check(HandleProjectileReflectionLeaseLookup(peer,Reply(fresh)) && peer.leaseQueries.Count==0 && reflectionLeaseReplies==1,"current reply");
        ProjectileReflectionLeaseLookup cache;
        Check(TryGetProjectileReflectionLease(peer,n,out cache) && ReferenceEquals(cache,n.reflectionLease),"identity-bound cache");
    }
    private void Expiry(){
        NetworkProjectile n=Add(1,false); TryEnqueueImmediateTier0LeaseQuery(n);
        ProjectileReflectionMessage expired=Reply(peer.leaseQueries[1]);
        Time.unscaledTime=2f;
        Check(ApplyProjectileReflectionLeaseReply(peer,expired.Lookup) && reflectionLeaseRejected==1 && n.reflectionLease==null &&
            peer.leaseQueries.Count==0,"exact 2s expires reply");
        QueueProjectileReflectionLeaseQueries(peer,2f);
        PendingReflectionLeaseQuery first=peer.leaseQueries[1];
        Time.unscaledTime=4f; QueueProjectileReflectionLeaseQueries(peer,4f);
        Check(reflectionLeaseExpired==1 && peer.leaseQueries[1].query.Nonce>first.query.Nonce,"pending sweep and retry");
        ReleaseLeaseLifetime(new object()); Check(peer.leaseQueries.Count==1,"unrelated lifetime");
        ReleaseLeaseLifetime(projectileReflectionLifetime); Check(peer.leaseQueries.Count==0,"current lifetime detached");
    }
    private long Window(){
        for(uint id=1;id<=32;id++)Add(id,id==29);
        QueueProjectileReflectionLeaseQueries(peer,0f);
        Check(peer.leaseQueries.Count==5 && peer.leaseQueries[29].query.Nonce==1 &&
            peer.leaseQueries[1].query.Nonce==2 && peer.leaseQueries[4].query.Nonce==5,"urgent then four ordinary");
        for(uint id=5;id<=32;id++)TryEnqueueImmediateTier0LeaseQuery(projectilesState.remoteProjectiles[id]);
        Check(peer.leaseQueries.Count==ProjectileReflectionDeliveryChannel.Window && peer.nextLeaseQuery==16 &&
            reflectionLeaseQueries==16 && !peer.leaseQueries.ContainsKey(31),"full window refuses without advancing");
        for(int i=0;i<2048;i++)QueueProjectileReflectionLeaseQueries(peer,0.1f);
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<8192;i++)QueueProjectileReflectionLeaseQueries(peer,0.1f);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(bytes==0 && peer.leaseQueries.Count==16 && peer.nextLeaseQuery==16,"warm full window allocation");
        return bytes;
    }
    private void Demand(){
        SetReflectionLeasePrefetch(false);
        NetworkProjectile ordinary=Add(3,false), demand=Add(9,false); Add(5,true);
        NoteProjectileReflectionLeaseDemand(9,demand.projectile);
        QueueProjectileReflectionLeaseQueries(peer,0f);
        Check(peer.leaseQueries.Count==2 && peer.leaseQueries[5].query.Nonce==1 && peer.leaseQueries[9].query.Nonce==2 &&
            !peer.leaseQueries.ContainsKey(ordinary.id),"disabled prefetch: urgent then demanded only");
        Check(demand.reflectionLeaseDemandUntil==4f,"demand window");
    }
    public static string RunW2006(){
        EtgMultiplayerPlugin a=Fixture(); a.Birth();
        EtgMultiplayerPlugin b=Fixture(); b.Expiry();
        EtgMultiplayerPlugin c=Fixture(); long bytes=c.Window();
        EtgMultiplayerPlugin d=Fixture(); d.Demand();
        return "checks="+(a.checks+b.checks+c.checks+d.checks)+"; window=16; frames=8192; allocated="+bytes+" B";
    }
} }
'@
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($dll in Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' -File) {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($dll.FullName)
})
$common = @($decls,$fixtureCases) + @(foreach ($n in 'Delivery','Messages','Observation','State','ReplicaState') {
    Read-Here ($combat + 'EtgMultiplayerProjectileReflection' + $n + '.cs')
})
function Run-Cases([string]$label,[string[]]$sources) {
    $ts = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($s in $sources) { Tree $s })
    $opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('W2006'+$label),$ts,$refs,$opts)
    $stream = [IO.MemoryStream]::new()
    try {
        $r = $comp.Emit($stream)
        if (!$r.Success) { throw (($r.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        $asm = [Reflection.Assembly]::Load($stream.ToArray())
        $asm.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true).GetMethod('RunW2006').Invoke($null,$null)
    } finally { $stream.Dispose() }
}
$before = Run-Cases 'Base' ($common+@($old))
$after = Run-Cases 'Current' ($common+@($flow,$hostUnit))
if ($before -cne $after) { throw "Baseline $before; current $after" }
Write-Output "PASS T3-P3-W20-06 baseline/current C#5: $after"
