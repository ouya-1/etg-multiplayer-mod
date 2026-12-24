$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')
$packetIndex=New-PacketDomainIndex

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$c=Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerCombat.cs') -Raw
$w=Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerWorld.cs') -Raw
function Slice($s,$first,$last) {
    $a=$s.IndexOf($first)
    if($a -lt 0){throw "Missing $first"}
    $b=$s.IndexOf($last,$a)
    if($b -lt 0){throw "Missing $last"}
    $s.Substring($a,$b-$a)
}
if(!$c.Contains('pending.packet = WrapWorldPacket(packet);')){throw 'Retry ownership changed'}
if(!$c.Contains('byte[] destination = carriesForce ? pending.envelope72 : pending.envelope68;') -or
   !$c.Contains('if (TryWrapWorldPacketInto(packet, destination)) pending.packet = destination;')){throw 'Pooled retry ownership changed'}
$find=Slice $c 'private bool TryFindEnemy(' 'private void ConfigureEnemyHitCollider'
$scan=Slice $find 'foreach (KeyValuePair<int, EnemyState>' 'id = -1;'
$findCounted=$find.Replace('if (pair.Value.actor != null','if (++visits > 0 && pair.Value.actor != null')
$scanCounted=$scan.Replace('if (pair.Value.actor != null','if (++visits > 0 && pair.Value.actor != null')
$ownership=Slice $c 'private const int HitCapacity =' 'private void ClearPendingEnemyHits()'
$flush=Slice $c 'private void FlushInitialHits()' 'private void TickPendingEnemyHits()'
$codec=Slice $c '[System.ThreadStatic] private static byte[] hit32' 'private void HandleEnemyHitBatch(byte[]'
function Core($name) {
    $raw=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc "EtgMultiplayer$name.cs")
    $m=[regex]::Match($raw,'(?s)^namespace EtgMultiplayer\s*\{(.*)\}\s*$')
    if(!$m.Success){throw "Missing production core $name"}
    $m.Groups[1].Value
}
$hitReplies=@([regex]::Matches($c,'(?m)^\s*public readonly List<CollectedHitAck> hitReplies = [^;]+;'))
if($hitReplies.Count -ne 1){throw 'Expected production hit reply ledger'}
$recoveryCore=Core 'EnemyReplicaRecoveryCore'
$hitScope=(Core 'CombatHitScopeCore').Replace('EtgMultiplayerPlugin.HitTicket','CombatPoolTest.HitTicket')
$code=@"
using System;
using System.Collections.Generic;
public class CombatPoolTest {
 class AIActor { public HealthHaver healthHaver; }
 class HealthHaver { public AIActor aiActor; }
 class EnemyState {
    public ushort wireId;
    public int floor=3;
    public AIActor actor;
 }
 Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
 
$recoveryCore
 readonly EnemyReplicaRecoveryCore enemyReplicaRecovery=new EnemyReplicaRecoveryCore(); bool sessionStarted=true, IsClient=true;
 int myFloor=3, hostFloorCounter=4, visits;
$(Slice $w 'private sealed class EnemyActorIdentity' 'private readonly Dictionary<int, byte[]> enemyDefinitionsById')
$(Slice $w 'private void InvalidateReplicaTargetFrame' 'private void UnindexEnemyActor')
$(Slice $w 'private void UnindexEnemyActor' 'private bool RemoveEnemyState')
$(Slice $w 'private bool TryGetEnemyStateByActor' 'private void BuryEnemyId')
$findCounted
 bool Old(HealthHaver health,out int id,out EnemyState enemy) {
    $scanCounted
    id=-1; enemy=null; return false;
 }
 static void Check(bool pass) { if(!pass)throw new Exception("combat parity or allocation failure"); }
 void Compare(HealthHaver h) {
    int a,b; EnemyState x,y;
    Check(Old(h,out a,out x)==TryFindEnemy(h,out b,out y) && a==b && x==y);
 }
 static class WireProtocol {
$(foreach ($n in 'Magic','Revision','EnvelopeSize','DatagramBudget','MaxInnerPayload','MsgEnemyHitBatch','MsgEnemyHitBatchAck') { (Get-TestMember -Index $packetIndex -Id "F:EtgMultiplayer.WireProtocol.$n").Source })
 }
$((Get-TestMember -Index $packetIndex -Id 'T:EtgMultiplayer.EnemyHitBatchAckWire').Source)
 class Peer { public uint originBinding=9; }
 public struct PeerHandle { public int id; public bool Equals(PeerHandle other){return id==other.id;} }
 public class PunchoutGunController {}
 static class Time {public static float unscaledTime=1f;}
 bool settlementPending;
 readonly Guid wireSessionId=Guid.NewGuid();
 uint sessionEpoch=1;
 uint LocalOriginBinding(){return 9;}
 bool IsWorldSessionEnvelopeReady(){return true;}
 readonly Dictionary<uint,PendingEnemyHit> pendingEnemyHits=new Dictionary<uint,PendingEnemyHit>(HitCapacity);
 internal sealed class KillSynergyCollision {}
 void ObserveLifeOrbAck(byte[] a){throw new Exception();}
 void ObservePunchoutAck(byte[] a){throw new Exception();}
$hitScope
 sealed class CombatState { $($hitReplies[0].Value) }
 readonly CombatState combatState=new CombatState();
 readonly CombatHitScopeCore combatHitScope=new CombatHitScopeCore();
 $ownership
 $flush
 enum DamageCategory { Unstoppable=5 }
 const int MaxPeers=3, WorldEnvelopeSize=36;
 const byte mySlot=1, ProtocolRevision=WireProtocol.Revision, MsgEnemyHit=32, MsgEnemyHitAck=33, EnemyHitNativePlayerSword=128,
 EnemyHitInstantSingle=60, EnemyHitDevolver=40, EnemyHitFreeze=44, EnemyHitWolf=48, EnemyHitNativePlayerExplosion=4, EnemyHitNativeBlueGuon=52;
 $((Get-TestMember -Index $packetIndex -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.Magic').Source)
 PeerHandle manualPeer=new PeerHandle {id=1};
 static bool IsWorldPayload(byte type){return true;}
 static void WriteCombatUInt32(byte[] a,int i,uint n){for(int k=0;k<4;k++)a[i+k]=(byte)(n>>(8*k));}
 static bool IsFinite(float x){return !float.IsNaN(x)&&!float.IsInfinity(x);}
 $(Get-HitBatchProjection $packetIndex)
 void HandleEnemyHitAck(byte[] a){throw new Exception();}
 void SendTo(byte[] d,PeerHandle h){throw new Exception();}
$codec
 byte[] retry=new byte[68], reply=new byte[26], snapshot=new byte[272];
 Peer peer=new Peer();
 int sends;
 void SendWorldPacket(byte[] d,PeerHandle h){
    bool hit=(sends++%2)==0;
    Check(d.Length==(hit?272:152) && d[4]==(hit?57:58) && d[6]==8);
    Check(d!=retry && d!=reply && hitBatchBuffers[d.Length]==null);
    Buffer.BlockCopy(d,0,snapshot,0,d.Length);
    for(int i=0;i<8;i++){
        Check(snapshot[hit?9+i*33+12:8+i*18]==(hit?retry[48]:reply[8]));
        if(hit)Check(BitConverter.ToUInt32(snapshot,9+i*33+12)==(uint)((i+1)*256+retry[48]));
    }
 }
 void Burst(byte seq){
    retry[48]=reply[8]=seq;
    collectingHitReplies=true;
    // Each retry now has a live lease and its own envelope. Use distinct
    // sequences sharing the byte checked by the original snapshot probe.
    for(int i=0;i<8;i++){
        uint sequence=(uint)((i+1)*256+seq);
        PendingEnemyHit hit=ReserveHit(sequence,false);
        hit.packet=hit.envelope68;
        Buffer.BlockCopy(retry,0,hit.packet,0,retry.Length);
        WriteCombatUInt32(hit.packet,48,sequence);
        hit.session=wireSessionId; hit.epoch=sessionEpoch; hit.origin=LocalOriginBinding();
        hit.peer=manualPeer; hit.slot=mySlot; hit.floor=myFloor; hit.expires=2f;
        PublishHit(hit);
        DispatchInitialHit(new HitTicket(hit),true);
        ReplyToEnemyHit(reply,manualPeer,peer);
    }
    FlushInitialHits(); FlushHitReplies();
    Check(queuedHitTickets.Count==0 && pendingEnemyHits.Count==8);
    for(int i=0;i<8;i++){
        uint sequence=(uint)((i+1)*256+seq);
        PendingEnemyHit hit=pendingEnemyHits[sequence];
        Check(hit.packet==hit.envelope68 && hit.packet[40]==32 && BitConverter.ToUInt32(hit.packet,48)==sequence);
        RetireIfCurrent(new HitTicket(hit));
    }
    Check(hitPool.count==HitCapacity && pendingEnemyHits.Count==0);
    Check(retry[48]==seq && retry[40]==32 && reply[8]==seq);
 }
 public void Run(){
    for(int i=1;i<=100;i++){
        AIActor actor=new AIActor();
        actor.healthHaver=new HealthHaver{aiActor=actor};
        BindEnemyState(i,new EnemyState{actor=actor});
    }
    EnemyState st=enemyStates[100];
    HealthHaver h=st.actor.healthHaver;
    h.aiActor=null; Compare(h);
    h.aiActor=enemyStates[1].actor; Compare(h);
    h.aiActor=st.actor; IsClient=false; Compare(h);
    sessionStarted=false; Compare(h); sessionStarted=true; IsClient=true;
    AIActor replacement=new AIActor();
    replacement.healthHaver=new HealthHaver{aiActor=replacement};
    RebindEnemyActor(st,replacement); Compare(h); Compare(replacement.healthHaver); Compare(null);
    int id; EnemyState found;
    visits=0;
    for(int i=0;i<10000;i++)Check(Old(enemyStates[i%100+1].actor.healthHaver,out id,out found)&&id==i%100+1);
    int before=visits; visits=0;
    for(int i=0;i<10000;i++)Check(TryFindEnemy(enemyStates[i%100+1].actor.healthHaver,out id,out found)&&id==i%100+1);
    Check(before==505000 && visits==0);
    Console.WriteLine("PASS 10000 lookups: roster visits "+before+" -> "+visits+"; null, mismatch, floor, rebind parity");
    WriteCombatUInt32(retry,36,Magic); retry[40]=32; retry[41]=1; retry[54]=128; retry[55]=63;
    Burst(1);
    // Cold slots reproduce the former two new byte[length] allocations per burst.
    long start=GC.GetAllocatedBytesForCurrentThread();
    for(int i=0;i<1000;i++){hitBatchBuffers[272]=hitBatchBuffers[152]=null; Burst((byte)(1+i%255));}
    long cold=GC.GetAllocatedBytesForCurrentThread()-start;
    byte[] hits=hitBatchBuffers[272], acks=hitBatchBuffers[152];
    start=GC.GetAllocatedBytesForCurrentThread();
    for(int i=0;i<1000;i++)Burst((byte)(1+i%255));
    long warm=GC.GetAllocatedBytesForCurrentThread()-start;
    Check(cold>=424000 && warm==0 && sends==4002 && hits==hitBatchBuffers[272] && acks==hitBatchBuffers[152]);
    Console.WriteLine("PASS 1000 hit + 1000 ACK batches (8 each), simulated synchronous copy: "+cold+" -> "+warm+" B; retry ownership OK");
 }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649,0414,0169'
[CombatPoolTest]::new().Run()
