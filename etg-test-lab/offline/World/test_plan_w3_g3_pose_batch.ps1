#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) src
$sourceFiles = @(Get-EtgmSourceFile $src)
function Source([string]$unit) {
    $hits = $sourceFiles.Where({ $_.Name -ceq "EtgMultiplayer$unit.cs" })
    if ($hits.Count -ne 1) { throw "Expected one source for $unit, found $($hits.Count)" }
    [IO.File]::ReadAllText((Get-TestInputPlainItem $hits[0].FullName).FullName)
}
$wire = Source PlayerPoseBatchWire
$s = Source Session
$start = [regex]::Matches($s, 'private readonly byte\[\] poseBatchScratch\b')
$end = [regex]::Matches($s, 'private void ApplyRemotePlayerPacket\(')
if ($start.Count -ne 1 -or $end.Count -ne 1 -or $start[0].Index -ge $end[0].Index) {
    throw 'Expected one Session pose relay slice.'
}
$body = $s.Substring($start[0].Index, $end[0].Index - $start[0].Index)
# Compile actual queue, fan-out and client code with deterministic offline transport/identity doubles.
$code = @'
using System.Collections.Generic;
using PeerHandle = System.Int32;
'@
$code += [Environment]::NewLine + $wire + @'
namespace EtgMultiplayer {
static class WireProtocol {
 public const uint Magic=0x4D475445;
 public const int MaxInnerPayload=1164;
 public const byte Revision=255, MsgPlayerPoseBatch=10, ScopeFloor=2;
}
public class PoseHarness {
 class Peer {
  public int assignedSlot; public uint originBinding; public float lastRx=0;
  public bool transportRecoveryPending=false, recoveryRequired=false, contentVerified=true;
 }
 const int MaxPeers=3, PlayerStatePacketSize=96, WorldEnvelopeSize=36, PeerTimeout=8;
 bool hosting=true, IsClient=false, localSessionLeftNatively=false, sessionStarted=false;
 int hostFloorCounter=0x1234, worldSends, worldTargets, fallbackSends;
 int manualPeer=99, mySlot=3, poseDropClientNotHost, envelopeOriginRejects, poseDropEnvelope,
     poseDropSlot, poseDropClientOwnSlot, poseDropClientIdentity, applied, sends;
 int[] poseRxBySlot=new int[4];
 Guid wireSessionId=Guid.NewGuid(); uint sessionEpoch=1;
 Dictionary<int,Peer> peers=new Dictionary<int,Peer>(), remotePlayers=new Dictionary<int,Peer>();
 bool IsCompletePacket(byte[] b){return b[4]==1;}
 bool RemoteIdentityAdmitted(int slot,uint binding,Peer p){return binding==p.originBinding;}
 void ApplyRemotePose(byte[] b,Peer p,int source,uint binding){
  Check(b[8]==p.assignedSlot && binding==p.originBinding); applied |= 1<<p.assignedSlot;
 }
 class Pool { public byte[] Rent(int size){return new byte[size];} public void Return(byte[] b){} }
 Pool poseSendBuffer=new Pool();
 static class EnvelopeCodec {
  public static void WriteInto(byte[] b,byte[] a,byte scope,ushort floor,uint epoch,Guid id,uint binding){
   Check(scope==2 && floor==BitConverter.ToUInt16(a,22));
   Array.Copy(a,0,b,36,a.Length);
  }
 }
 void SendTo(byte[] b,int target){
  sends++;
  if(b.Length==132){Check(b[41]==1 && target!=1);fallbackSends++;return;}
  Check(!sessionStarted);
  CheckBatch(b,target);
 }
 enum SendResult { Sent }
 SendResult TrySendWorldPacketToPeer(byte[] b,PeerHandle target){
  Check(sessionStarted);
  CheckBatch(b,target);
  worldSends++; worldTargets |= 1<<target;
  return SendResult.Sent;
 }
 void CheckBatch(byte[] b,int target){
  Check(ValidatePlayerPoseBatchPacket(b) && b[6]==2);
  int slots=0;
  for(int p=8;p<b.Length;p+=102){
   int slot=b[p+11]; Check(slot!=target && slot==b[p+14] && PlayerPoseBatchWire.Origin(b,p)==peers[slot].originBinding);
   if(sessionStarted)Check(BitConverter.ToUInt16(b,p+PlayerPoseBatchWire.Prefix+22)==hostFloorCounter);
   slots |= 1<<slot;
  }
  Check((slots | (1<<target))==14);
 }
 static void Check(bool ok){if(!ok)throw new Exception("pose assertion failed");}
'@
$code += $body + @'
 public void Run(){
  byte[][] a=new byte[4][]; uint[] ids=new uint[4];
  for(int i=0;i<4;i++){
   ids[i]=0x81234560u+(uint)i;
   Peer peer=new Peer{assignedSlot=i,originBinding=ids[i]};
   remotePlayers.Add(i,peer); if(i>0)peers.Add(i,peer);
   a[i]=new byte[96]; Array.Copy(BitConverter.GetBytes(WireProtocol.Magic),a[i],4);
   a[i][4]=1;a[i][5]=a[i][8]=(byte)i;
   byte[] b=new byte[8+102*(i+1)];
   Check(PlayerPoseBatchWire.TryEncodeBatch(b,a,ids,i+1,96));
   for(int j=0;j<=i;j++){
    Check(PlayerPoseBatchWire.Origin(b,8+102*j)==ids[j]);
    for(int k=0;k<96;k++)Check(b[14+j*102+k]==a[j][k]);
   }
   if(i==2){
    b[110]^=32; IsClient=true; HandlePlayerPoseBatch(b,98); Check(applied==0);
    HandlePlayerPoseBatch(b,99); Check(applied==5 && poseDropClientIdentity==1); IsClient=false;
   }
   foreach(int k in new int[]{0,4,5,6,7,12,18}){
    b[k]^=64; Check(!ValidatePlayerPoseBatchPacket(b)); b[k]^=64;
   }
   Array.Clear(b,8,4);Check(!ValidatePlayerPoseBatchPacket(b));
  }
  RelayRemotePose(a[1],1,1,ids[1]);FlushRelayedPlayerPoseBatches();
  Check(sends==2 && fallbackSends==2 && worldSends==0);sends=0;
  sessionStarted=true;
  for(int j=1;j<=3;j++){
   a[j][22]=0x34; a[j][23]=0x12;
   RelayRemotePose(a[j],j,j,ids[j]);
  }
  FlushRelayedPlayerPoseBatches(); Check(sends==0 && worldSends==3 && worldTargets==14);
  worldSends=worldTargets=0;
  for(int j=1;j<=3;j++){
   a[j][23]=0x13; // Same low byte, wrong floor. Neither route may forward it.
   RelayRemotePose(a[j],j,j,ids[j]);
  }
  FlushRelayedPlayerPoseBatches(); Check(sends==0 && worldSends==0);
  sessionStarted=false;
  for(int j=1;j<=3;j++){RelayRemotePose(a[j],j,j,ids[j]);Array.Clear(a[j],0,96);}
  FlushRelayedPlayerPoseBatches(); FlushRelayedPlayerPoseBatches();
  Check(sends==3 && fallbackSends==2 && worldSends==0);
  Console.WriteLine("POSE_BATCH PASS fallback=132 worldBatches=3 wrongFloorSends=0");
  Console.WriteLine("PASS 1..4 origins, sibling isolation, overwrite, fallback. Codec 3->1; host remote relays 6->3; including separate local sends 9->6.");
 }
}}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[EtgMultiplayer.PoseHarness]::new().Run()
