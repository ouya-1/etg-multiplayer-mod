$ErrorActionPreference='Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$s=Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerCombat.cs') -Raw
$world = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerWorld.cs')
$dispatch = [regex]::Match($world,'(?ms)^        private readonly List<byte\[\]> nestedHitReceive =.*?^        \}').Value
if (!$dispatch.Contains('private void DispatchClientWorldPacket(')) { throw 'Missing client dispatch' }
$start=$s.IndexOf('[System.ThreadStatic] private static byte[] hit32')
$end=$s.IndexOf('private string RemoteHitSource')
$owner=$s.IndexOf('private const int HitCapacity =')
$ownerEnd=$s.IndexOf('[System.Runtime.InteropServices.StructLayout',$owner)
$ack=[regex]::Match($s,'(?ms)^        private void HandleEnemyHitAck\(byte\[\] data\).*?^        \}').Value
if($owner -lt 0 -or $ownerEnd -le $owner -or !$ack){throw 'missing retry ownership'}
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
$inline=Slice '                byte[] appliedAck = BuildHitAck(' '                // P1-1: the index/query half'
$finish=Slice '                byte[] ack = BuildHitAck(hit.sequence' '                // ApplyDamage is the expensive'
$build=Slice '        private static byte[] BuildHitAck(' '        // The ACK dispatcher'
$ackBody=$ack.Replace('void HandleEnemyHitAck(', 'void HandleEnemyHitAckBody(')
$code=@"
using System;
using System.Collections.Generic;
public class HitTest {
 class WireProtocol { public const int MaxInnerPayload=1164; public const byte MsgEnemyHitBatch=57, MsgEnemyHitBatchAck=58; }
 class Peer { public int assignedSlot=1; }
 struct PeerHandle { public bool Equals(PeerHandle p){return true;} }
 class PunchoutGunController {}
 static class Time { public const float unscaledTime=0; }
 const bool IsClient=true;
 bool settlementPending=false;
 const uint sessionEpoch=1;
 const int myFloor=1;
 Guid wireSessionId=Guid.NewGuid();
 uint LocalOriginBinding(){return 7;}
 bool IsWorldSessionEnvelopeReady(){return true;}
 readonly Dictionary<uint,PendingEnemyHit> pendingEnemyHits=new Dictionary<uint,PendingEnemyHit>(HitCapacity);
$($s.Substring($owner,$ownerEnd-$owner))
$ackBody
 readonly byte[][] envelopeBorrowBuffers = new byte[WireProtocol.MaxInnerPayload + 1][];
 $dispatch
 void HandleWorldPacket(byte[] data, PeerHandle peer){
 Check(data[4] == WireProtocol.MsgEnemyHitBatchAck);
 HandleEnemyHitBatchAck(data);
 }
 enum DamageCategory { Unstoppable=4 }
 const int MaxPeers=3, WorldEnvelopeSize=36;
 const byte mySlot=1, ProtocolRevision=255, MsgEnemyHit=32, MsgEnemyHitAck=33, EnemyHitNativePlayerSword=128,
 EnemyHitInstantSingle=60, EnemyHitDevolver=40, EnemyHitFreeze=44, EnemyHitWolf=48, EnemyHitNativePlayerExplosion=4, EnemyHitNativeBlueGuon=52;
 const uint Magic=123;
 PeerHandle manualPeer=new PeerHandle();
 static bool IsWorldPayload(byte type){return true;}
 static void WriteCombatUInt32(byte[] a,int i,uint n){for(int k=0;k<4;k++)a[i+k]=(byte)(n>>(8*k));}
 static bool IsFinite(float x){return !float.IsNaN(x)&&!float.IsInfinity(x);}
 static bool IsCompletePacket(byte[] h){return BitConverter.ToUInt32(h,0)==Magic;}
 List<byte[]> sent=new List<byte[]>();
 void SendTo(byte[] d,PeerHandle h){sent.Add((byte[])d.Clone());}
 void SendWorldPacket(byte[] d,PeerHandle h){sent.Add((byte[])d.Clone());}
 $history
 $build
 struct Vector3 { public static Vector3 zero {get{return default(Vector3);}} }
 static byte[] BuildPacket(byte op,byte slot,Vector3 point) {
 byte[] packet=new byte[24];WriteCombatUInt32(packet,0,Magic);packet[4]=op;packet[5]=slot;return packet;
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
 return;
 }
 float applied=BitConverter.ToSingle(d,16), remaining=2;
 Check(++calls==sequence && applied==sequence);
 $inline
 }
 void FinishDeferred(){
 Deferred hit=delayed;
 delayed=null;
 HitHistory history;
 float applied=++calls, remaining=1;
 $finish
 }
 void ObserveLifeOrbAck(byte[] a){
 Check(a==hitAckScratch && a[4]==33 && a.Length==24);
 }
 void ObservePunchoutAck(byte[] a){
 Check(a==hitAckScratch && a[4]==33 && currentHitAck.sequence==BitConverter.ToUInt32(a,8));
 }
 void HandleEnemyHitAck(byte[] a){
 uint seq=BitConverter.ToUInt32(a,8);
 Check(a==hitAckScratch && a[4]==33 && a.Length==24 && BitConverter.ToSingle(a,12)==seq);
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
 Check(ValidateEnemyHitBatchPacket(batch));
 byte[] bad=(byte[])batch.Clone();bad[8]=35;Check(!ValidateEnemyHitBatchPacket(bad));
 bad=(byte[])batch.Clone();WriteCombatUInt32(bad,25,0x7fc00000);Check(!ValidateEnemyHitBatchPacket(bad));
 Array.Resize(ref bad,1165); Check(!ValidateEnemyHitBatchPacket(bad));
 HandleEnemyHitBatch(batch,manualPeer,peer);Check(sent.Count==1 && calls==8);
 byte[] ack=sent[0];Check(ValidateEnemyHitBatchAckPacket(ack));
 bad=(byte[])ack.Clone();WriteCombatUInt32(bad,12,0x7fc00000);Check(!ValidateEnemyHitBatchAckPacket(bad));
 byte[] part=(byte[])ack.Clone();Array.Resize(ref part,64);part[6]=4;
 DispatchClientWorldPacket(part,manualPeer);Check(pendingEnemyHits.Count==4 && hooks==4 && hitPool.count==508);
 HandleEnemyHitBatch(batch,manualPeer,peer);Check(calls==8 && sent.Count==2);
 DispatchClientWorldPacket(sent[1],manualPeer); Check(pendingEnemyHits.Count==0 && hooks==12 && hitPool.count==512);
 long before=GC.GetAllocatedBytesForCurrentThread();
 for(int i=0;i<100;i++)DispatchClientWorldPacket(ack,manualPeer);
 long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
 Check(hooks==12+800 && bytes==0);
 // Delayed applications must not receive an early zero ACK on retry.
 byte[] one=new byte[32];Buffer.BlockCopy(batch,9,one,0,32);
 WriteCombatUInt32(one,12,9);WriteCombatSingle(one,16,9f);
 HandleEnemyHit(one,manualPeer,peer);HandleEnemyHit(one,manualPeer,peer);
 Check(sent.Count==2 && delayed!=null && calls==8 && hitHistories[peer].queued.Contains(9));
 FinishDeferred();HandleEnemyHit(one,manualPeer,peer);
 Check(calls==9 && sent.Count==4 && BitConverter.ToSingle(sent[2],12)==9f
    && BitConverter.ToSingle(sent[3],12)==9f && !hitHistories[peer].queued.Contains(9)
    && hitHistories[peer].acknowledgements[9]!=sent[3]);
 Console.WriteLine("PASS codec (simulated whitelist): 8 hits -> 1 packet, 8 replies -> 1 packet, 800 decoded ACKs: "+bytes+" B; order, partial ACK, duplicate, malformed, NaN, oversize OK");
 }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[HitTest]::new().Run()
