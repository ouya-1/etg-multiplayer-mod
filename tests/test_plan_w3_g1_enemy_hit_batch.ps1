$ErrorActionPreference='Stop'
$s=Get-Content (Join-Path $PSScriptRoot '../src/EtgMultiplayerCombat.cs') -Raw
$start=$s.IndexOf('[System.ThreadStatic] private static byte[] hit32')
$end=$s.IndexOf('private readonly List<uint> initialHitOrder')
if($start -lt 0 -or $end -le $start -or !$s.Contains('HandleEnemyHitAck(scratch);') -or !$s.Contains('history.acknowledgements.TryGetValue(sequence, out oldAck)')){throw 'missing hook or dedup'}
# Exercise the production codec against a fake transport, hit history and hook.
$code=@"
using System;
using System.Collections.Generic;
public class HitTest {
 class WireProtocol { public const int MaxInnerPayload=1164; public const byte MsgEnemyHitBatch=57, MsgEnemyHitBatchAck=58; }
 class Peer { public int assignedSlot=1; }
 struct PeerHandle {}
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
 void SendTo(byte[] d,PeerHandle h){sent.Add(d);}
 void SendWorldPacket(byte[] d,PeerHandle h){sent.Add(d);}
 HashSet<uint> seen=new HashSet<uint>(), pending=new HashSet<uint>();
 int calls, hooks;
 void HandleEnemyHit(byte[] d,PeerHandle h,Peer peer){
 uint seq=BitConverter.ToUInt32(d,12);
 if(seen.Add(seq)) Check(++calls==seq && BitConverter.ToSingle(d,16)==seq);
 byte[] a=new byte[24]; WriteCombatUInt32(a,8,seq); Buffer.BlockCopy(d,16,a,12,4);
 ReplyToEnemyHit(a,h,peer);
 }
 void ObserveLifeOrbAck(byte[] a){
 Check(a==hitAckScratch && a[4]==33 && a.Length==24);
 }
 void HandleEnemyHitAck(byte[] a){
 uint seq=BitConverter.ToUInt32(a,8);
 Check(a==hitAckScratch && a[4]==33 && a.Length==24 && BitConverter.ToSingle(a,12)==seq);
 pending.Remove(seq); hooks++;
 }
 static void Check(bool ok,[System.Runtime.CompilerServices.CallerLineNumber] int line=0){if(!ok)throw new Exception("assertion failed "+line);}
$($s.Substring($start,$end-$start))
 public void Run(){
 Peer peer=new Peer();
 for(uint i=1;i<=8;i++){
 byte[] d=new byte[68]; WriteCombatUInt32(d,36,Magic); d[40]=32;d[41]=1;
 WriteCombatUInt32(d,48,i); Buffer.BlockCopy(BitConverter.GetBytes((float)i),0,d,52,4);
 queuedHitPackets.Add(d); pending.Add(i);
 }
 FlushQueuedEnemyHitBatch(); Check(sent.Count==1);
 byte[] batch=sent[0];sent.Clear();
 Check(ValidateEnemyHitBatchPacket(batch));
 byte[] bad=(byte[])batch.Clone();bad[8]=35;Check(!ValidateEnemyHitBatchPacket(bad));
 bad=(byte[])batch.Clone();WriteCombatUInt32(bad,25,0x7fc00000);Check(!ValidateEnemyHitBatchPacket(bad));
 Array.Resize(ref bad,1165); Check(!ValidateEnemyHitBatchPacket(bad));
 HandleEnemyHitBatch(batch,manualPeer,peer);Check(sent.Count==1 && calls==8);
 byte[] ack=sent[0];Check(ValidateEnemyHitBatchAckPacket(ack));
 bad=(byte[])ack.Clone();WriteCombatUInt32(bad,12,0x7fc00000);Check(!ValidateEnemyHitBatchAckPacket(bad));
 byte[] part=(byte[])ack.Clone();Array.Resize(ref part,64);part[6]=4;
 HandleEnemyHitBatchAck(part);Check(pending.Count==4 && hooks==4);
 HandleEnemyHitBatch(batch,manualPeer,peer);Check(calls==8 && sent.Count==2);
 HandleEnemyHitBatchAck(sent[1]); Check(pending.Count==0 && hooks==12);
 long before=GC.GetAllocatedBytesForCurrentThread();
 for(int i=0;i<100;i++)HandleEnemyHitBatchAck(ack);
 long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
 Check(hooks==12+800 && bytes==0);
 Console.WriteLine("PASS codec (simulated whitelist): 8 hits -> 1 packet, 8 replies -> 1 packet, 800 decoded ACKs: "+bytes+" B; order, partial ACK, duplicate, malformed, NaN, oversize OK");
 }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[HitTest]::new().Run()
