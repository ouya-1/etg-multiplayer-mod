#requires -Version 7.0
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $PSScriptRoot '../../../src')
function CombatMember($name) {
    (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.EtgMultiplayerPlugin' -Kind Method -Name $name).Source
}

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$s=Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerCombat.cs') -Raw
$ownerFields = (New-TestProjection -Index $index -MemberIds @(
    'F:EtgMultiplayer.EtgMultiplayerPlugin.nestedHitReceive'
    'F:EtgMultiplayer.EtgMultiplayerPlugin.hitReceiveDepth'
    'F:EtgMultiplayer.EtgMultiplayerPlugin.HitCapacity'
    'F:EtgMultiplayer.EtgMultiplayerPlugin.MaxHitAckRecords'
    'F:EtgMultiplayer.EtgMultiplayerPlugin.MaxHitAckDepth'
)).Code
$start=$s.IndexOf('[System.ThreadStatic] private static byte[] hit32')
$end=$s.IndexOf('private string RemoteHitSource')
$ack=CombatMember 'HandleEnemyHitAck'
if($start -lt 0 -or $end -le $start -or !$s.Contains('HandleEnemyHitAck(scratch);') -or !$s.Contains('history.acknowledgements.TryGetValue(sequence, out oldAck)')){throw 'missing hook or dedup'}
# Exercise production codec, host dedup/deferred reply branches and client
# retirement. Only Unity's hit application, transport and prefix are doubles.
function Slice($left, $right) {
    $a=$s.IndexOf($left,[StringComparison]::Ordinal)
    if($a -lt 0){throw "Missing $left"}
    $b=$s.IndexOf($right,$a,[StringComparison]::Ordinal)
    if($b -le $a){throw "Missing end $right"}
    $s.Substring($a,$b-$a)
}
$history=Slice 'private sealed class HitHistory' 'private sealed class PlayerRunStats'
$dedup=Slice '            HitHistory history;' '            float applied = 0f;'
$defer=Slice '                    history.seen[sequence % 2048] = sequence;' '                    hostHitsDeferred++;'
$hostHit=CombatMember 'HandleEnemyHit'
$drain=CombatMember 'DrainHitRecords'
if (!(CombatMember 'DrainDeferredHostHits').Contains('DrainHitRecords(budget);')) { throw 'Deferred drain route changed' }
$inline='ReplyFinalHit(history, sequence, id, applied, remaining, source, connection, personal);'
$wait='ReplyToEnemyHit(null, source, connection, sequence);'
if (!$hostHit.Contains($inline) -or !$hostHit.Contains($wait)) { throw 'Host final/waiting routes changed' }
$finish=@'
if (hit.connection != null && hitHistories.TryGetValue(hit.connection, out history))
    history.queued.Remove(hit.sequence);
ReplyFinalHit(history, hit.sequence, hit.id, applied, remaining, hit.source, hit.connection, personal);
'@
if (!(($drain -replace '\s','').Contains(($finish -replace '\s','')))) { throw 'Deferred final route changed' }
$build=CombatMember 'BuildHitAck'
$final=CombatMember 'ReplyFinalHit'
$scope=(Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CombatHitScopeCore').Source.Replace('EtgMultiplayerPlugin.HitTicket','HitTest.HitTicket')
$ackBody=$ack.Replace('void HandleEnemyHitAck(', 'void HandleEnemyHitAckBody(')
$code=@"
using System;
using System.Collections.Generic;
$scope
public class HitTest {
 static class WireProtocol {
$(foreach ($n in 'Magic','Revision','EnvelopeSize','DatagramBudget','MaxInnerPayload','MsgEnemyHitBatch','MsgEnemyHitBatchAck') { (Get-TestMember -Index $index -Id "F:EtgMultiplayer.WireProtocol.$n").Source })
 }
$((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EnemyHitBatchAckWire').Source)
 class Peer { public int assignedSlot=1; public uint originBinding=7; }
 internal struct PeerHandle { public int id; public bool Equals(PeerHandle p){return id==p.id;} }
 internal class PunchoutGunController {}
 internal class KillSynergyCollision { public HitTicket hit = default(HitTicket); }
 static class Time { public const float unscaledTime=0; }
 const bool IsClient=true;
 bool settlementPending=false;
 const uint sessionEpoch=1;
 const int myFloor=1,hostFloorCounter=1;
 readonly CombatHitScopeCore combatHitScope=new CombatHitScopeCore();
 sealed class CombatState { public readonly List<CollectedHitAck> hitReplies=new List<CollectedHitAck>(); }
 readonly CombatState combatState=new CombatState();
 Guid wireSessionId=Guid.NewGuid();
 uint LocalOriginBinding(){return 7;}
 bool IsWorldSessionEnvelopeReady(){return true;}
 readonly Dictionary<uint,PendingEnemyHit> pendingEnemyHits=new Dictionary<uint,PendingEnemyHit>(HitCapacity);
$ownerFields
$(Slice 'internal sealed class PendingEnemyHit' '[System.Runtime.InteropServices.StructLayout')
$ackBody
 readonly byte[][] envelopeBorrowBuffers = new byte[WireProtocol.MaxInnerPayload + 1][];
 $(CombatMember 'DispatchClientWorldPacket')
 void HandleWorldPacket(byte[] data, PeerHandle peer){
 Check(peer.Equals(manualPeer));
 if(data[4]==WireProtocol.MsgEnemyHitBatchAck) HandleEnemyHitBatchAck(data);
 else { Check(data[4]==MsgEnemyHitAck); HandleEnemyHitAckBody(data); }
 }
 enum DamageCategory { Unstoppable=5 }
 const int MaxPeers=3, WorldEnvelopeSize=36;
 const byte mySlot=1, ProtocolRevision=WireProtocol.Revision, MsgEnemyHit=32, MsgEnemyHitAck=33, EnemyHitNativePlayerSword=128,
 EnemyHitInstantSingle=60, EnemyHitDevolver=40, EnemyHitFreeze=44, EnemyHitWolf=48, EnemyHitNativePlayerExplosion=4, EnemyHitNativeBlueGuon=52;
 $((Get-TestMember -Index $index -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.Magic').Source)
 PeerHandle manualPeer=new PeerHandle{id=1};
 static bool IsWorldPayload(byte type){return true;}
 static void WriteCombatUInt32(byte[] a,int i,uint n){for(int k=0;k<4;k++)a[i+k]=(byte)(n>>(8*k));}
 static bool IsFinite(float x){return !float.IsNaN(x)&&!float.IsInfinity(x);}
 $(Get-HitBatchProjection $index)
 List<byte[]> sent=new List<byte[]>();
 void SendTo(byte[] d,PeerHandle h){sent.Add((byte[])d.Clone());}
 void SendWorldPacket(byte[] d,PeerHandle h){sent.Add((byte[])d.Clone());}
 $history
 $build
 $final
 struct Vector3 { public static Vector3 zero {get{return default(Vector3);}} }
 static byte[] BuildPacket(byte op,byte slot,Vector3 point) {
 byte[] packet=new byte[24];WriteCombatUInt32(packet,0,Magic);packet[4]=op;packet[5]=slot;packet[7]=ProtocolRevision;return packet;
 }
 static void WriteCombatSingle(byte[] p,int i,float x){Buffer.BlockCopy(BitConverter.GetBytes(x),0,p,i,4);}
 static void WriteCombatUInt16(byte[] p,int i,ushort n){p[i]=(byte)n;p[i+1]=(byte)(n>>8);}
 readonly Dictionary<Peer,HitHistory> hitHistories=new Dictionary<Peer,HitHistory>();
 class Deferred { public uint sequence; public int id; public PeerHandle source; public Peer connection; }
 Deferred delayed;
 int calls, hooks;
 void HandleEnemyHit(byte[] d,PeerHandle source,Peer connection){
 uint sequence=BitConverter.ToUInt32(d,12);
 int id=BitConverter.ToUInt16(d,8);
 $dedup
 if(sequence==9) {
 Check(delayed==null); delayed=new Deferred {sequence=sequence,id=id,source=source,connection=connection};
  $defer
  $wait
 return;
 }
 float applied=BitConverter.ToSingle(d,16), remaining=2, personal=applied+10;
 Check(++calls==sequence && applied==sequence);
 $inline
 }
 void FinishDeferred(){
 Deferred hit=delayed;
 delayed=null;
  HitHistory history=null;
 float applied=++calls, remaining=1, personal=applied+10;
 $finish
 }
 byte[] reenter;
 bool throwNested;
 byte[] CurrentScratch(){return hitAckScratchDepth==1 ? hitAckScratch : nestedHitAckScratch[hitAckScratchDepth-2];}
 void ObserveLifeOrbAck(byte[] a){
 Check(a==CurrentScratch() && a[4]==33 && a.Length==26);
 if(throwNested && hitAckScratchDepth==2){
  Check(combatHitScope.Ack.owner!=null && currentHitAckBatch!=envelopeBorrowBuffers[currentHitAckBatch.Length]);
  throw new InvalidOperationException("nested observer");
 }
 if(reenter!=null){
  uint sequence=combatHitScope.Ack.sequence;
  byte[] outer=currentHitAckBatch, inner=reenter; reenter=null;
  DispatchClientWorldPacket(inner,manualPeer);
  Check(object.ReferenceEquals(currentHitAckBatch,outer) && combatHitScope.Ack.sequence==sequence
     && BitConverter.ToUInt32(a,8)==sequence);
 }
 a[8]=0; // The following production observer must see a newly decoded ACK.
 }
 void ObservePunchoutAck(byte[] a){
 Check(a==CurrentScratch() && a[4]==33 && combatHitScope.Ack.sequence==BitConverter.ToUInt32(a,8));
 }
 void HandleEnemyHitAck(byte[] a){
 uint seq=BitConverter.ToUInt32(a,8);
 Check(a==CurrentScratch() && a[4]==33 && a.Length==26 && BitConverter.ToSingle(a,12)==seq && BitConverter.ToSingle(a,22)==seq+10);
 HandleEnemyHitAckBody(a); hooks++;
 }
 static void Check(bool ok,[System.Runtime.CompilerServices.CallerLineNumber] int line=0){if(!ok)throw new Exception("assertion failed "+line);}
$($s.Substring($start,$end-$start))
 public void Run(){
 Peer peer=new Peer();
 for(uint i=1;i<=8;i++){
 PendingEnemyHit hit=ReserveHit(i,false);
 byte[] d=hit.envelope68; WriteCombatUInt32(d,36,Magic); d[40]=32;d[41]=1;
 WriteCombatUInt32(d,48,i); Buffer.BlockCopy(BitConverter.GetBytes((float)i),0,d,52,4);
 hit.packet=d; hit.session=wireSessionId; hit.epoch=sessionEpoch; hit.origin=LocalOriginBinding();
 hit.peer=manualPeer; hit.slot=mySlot; hit.floor=myFloor; hit.expires=4;
 PublishHit(hit);
 DispatchInitialHit(new HitTicket(hit),true);
 }
 FlushInitialHits(); Check(sent.Count==1);
 byte[] batch=sent[0];sent.Clear();
 Check(CombatPacketRules.ValidateEnemyHitBatchPacket(batch));
 byte[] bad=(byte[])batch.Clone();bad[8]=35;Check(!CombatPacketRules.ValidateEnemyHitBatchPacket(bad));
 bad=(byte[])batch.Clone();WriteCombatUInt32(bad,25,0x7fc00000);Check(!CombatPacketRules.ValidateEnemyHitBatchPacket(bad));
 Array.Resize(ref bad,1165); Check(!CombatPacketRules.ValidateEnemyHitBatchPacket(bad));
  HandleEnemyHitBatch(batch,new PeerHandle{id=2},new Peer{assignedSlot=2,originBinding=8});
  Check(sent.Count==0 && calls==0);
  HandleEnemyHitBatch(batch,manualPeer,peer);Check(sent.Count==1 && calls==8);
 byte[] ack=sent[0];Check(ValidateEnemyHitBatchAckPacket(ack));
 bad=(byte[])ack.Clone();WriteCombatUInt32(bad,12,0x7fc00000);Check(!ValidateEnemyHitBatchAckPacket(bad));
 byte[] part=(byte[])ack.Clone();Array.Resize(ref part,80);part[6]=4;
 envelopeBorrowBuffers[ack.Length]=ack;
 envelopeBorrowBuffers[part.Length]=part;
 reenter=part; throwNested=true;
 try { DispatchClientWorldPacket(ack,manualPeer); Check(false); }
 catch(InvalidOperationException failure){ Check(failure.Message=="nested observer"); }
 throwNested=false;
 Check(hitReceiveDepth==0 && hitAckScratchDepth==0 && currentHitAckBatch==null && combatHitScope.Ack.owner==null);
 Check(envelopeBorrowBuffers[ack.Length]==ack && envelopeBorrowBuffers[part.Length]==part);
 Check(pendingEnemyHits.Count==8 && hooks==0 && hitPool.count==504);
 foreach(HitTicket[] owners in hitAckOwners) foreach(HitTicket ticket in owners) Check(ticket.owner==null);
 DispatchClientWorldPacket(part,manualPeer);Check(pendingEnemyHits.Count==4 && hooks==4 && hitPool.count==508);
 HandleEnemyHitBatch(batch,manualPeer,peer);Check(calls==8 && sent.Count==2);
 DispatchClientWorldPacket(sent[1],manualPeer); Check(pendingEnemyHits.Count==0 && hooks==12 && hitPool.count==512);
 long before=GC.GetAllocatedBytesForCurrentThread();
 for(int i=0;i<100;i++)DispatchClientWorldPacket(ack,manualPeer);
 long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
 Check(hooks==12+800 && bytes==0);
  reenter=part; envelopeBorrowBuffers[ack.Length]=ack;
  DispatchClientWorldPacket(ack,manualPeer);
  Check(reenter==null && hooks==824 && hitAckScratchDepth==0 && combatHitScope.Ack.sequence==0
     && object.ReferenceEquals(envelopeBorrowBuffers[ack.Length],ack));
  PendingEnemyHit deferred=ReserveHit(9,false); deferred.session=wireSessionId; deferred.origin=LocalOriginBinding();
  deferred.epoch=sessionEpoch; deferred.peer=manualPeer; deferred.floor=myFloor; deferred.slot=mySlot; deferred.expires=4;
  PublishHit(deferred);
  byte[] one=new byte[32];Buffer.BlockCopy(batch,9,one,0,32);
  WriteCombatUInt32(one,12,9);WriteCombatSingle(one,16,9f);
  HandleEnemyHit(one,manualPeer,peer);HandleEnemyHit(one,manualPeer,peer);
  Check(sent.Count==4 && delayed!=null && calls==8 && hitHistories[peer].queued.Contains(9));
  for(int i=2;i<4;i++){
   byte[] wait=sent[i];
   Check(wait[4]==MsgEnemyHitAck && BitConverter.ToUInt32(wait,8)==0 && BitConverter.ToUInt32(wait,28)==9);
   byte[] foreign=(byte[])wait.Clone();WriteCombatUInt32(foreign,20,8);
   DispatchClientWorldPacket(foreign,manualPeer); Check(deferred.expires==(i==2?4f:8f));
   foreign=(byte[])wait.Clone();WriteCombatUInt32(foreign,24,2);
   DispatchClientWorldPacket(foreign,manualPeer); Check(deferred.expires==(i==2?4f:8f));
   DispatchClientWorldPacket(wait,manualPeer); Check(pendingEnemyHits.Count==1 && deferred.expires==8f);
  }
  FinishDeferred();HandleEnemyHit(one,manualPeer,peer);
  Check(calls==9 && sent.Count==6 && BitConverter.ToSingle(sent[4],12)==9f
     && BitConverter.ToSingle(sent[5],12)==9f && BitConverter.ToSingle(sent[5],22)==19f && !hitHistories[peer].queued.Contains(9)
     && hitHistories[peer].acknowledgements[9]!=sent[5]);
  DispatchClientWorldPacket(sent[4],manualPeer);DispatchClientWorldPacket(sent[5],manualPeer);
  DispatchClientWorldPacket(sent[2],manualPeer);
  Check(pendingEnemyHits.Count==0 && hitPool.count==512 && calls==9);
 Console.WriteLine("PASS codec (simulated whitelist): 8 hits -> 1 packet, 8 replies -> 1 packet, 800 decoded ACKs: "+bytes+" B; order, partial/nested/throw/final ACK, duplicate, waiting, binding/floor/slot, malformed, NaN, oversize OK");
 }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[HitTest]::new().Run()
