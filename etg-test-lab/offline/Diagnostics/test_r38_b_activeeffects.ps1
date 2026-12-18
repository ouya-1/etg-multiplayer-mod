#requires -Version 7
$ErrorActionPreference='Stop'
$s = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain ActiveEffects
function Part($a,$b){
    $i=$s.IndexOf($a)
    if($i -lt 0){throw $a}
    $j=$s.IndexOf($b,$i)
    if($j -lt 0){throw $b}
    $s.Substring($i,$j-$i)
}
# Compile the production branches with only transport, clock and game state stubbed.
$lookup=Part 'Guid boundOwner;' '// A receipt echoes'
$replay=Part 'if (replayedReceipt != null)' 'bool terminal = ordinaryRejection'
$check=Part 'if (terminal && (packet[ActiveItemRequestFlagsOffset]' 'if (!terminal && (retired'
$tick=Part 'private void ResendUnconfirmedActiveItemAnswers(' 'private bool TryPeerBySlot('
$send=Part 'private ActiveItemAnswer.Delivery SendActiveItemAnswerToConsumers(' '// A profile whose meaning includes'
$model=Part 'private sealed class ActiveItemAnswer' 'private static long ActiveItemRateKey('
$model=$model.Substring($model.IndexOf('public byte[] packet;'))
$constants = [regex]::Matches($s,'private const (?:int|byte|float) (?:ActiveItem(?:ProfileOffset|RequestFlagsOffset|ResendQuota|RequestFlagsReceipt|ResultExecuted|ResultRejected|ReasonIndeterminate|ReceiptRejected|AnswerResendInterval)|ActiveProfile(?:GoopLine|Drill|CorpseBlast)|CorpseBlastRequestShoot) = [^;]+;').Value -join [Environment]::NewLine
Add-Type -CompilerOptions '/langversion:5','/nowarn:0649' -TypeDefinition @"
using System;
using System.Collections.Generic;
using PeerHandle=System.Int32;
public class R38B {
 struct Vector2 {
    public float x,y;
    public Vector2(float x,float y){this.x=x;this.y=y;}
    public static bool operator ==(Vector2 a, Vector2 b){return a.x==b.x && a.y==b.y;}
    public static bool operator !=(Vector2 a, Vector2 b){return !(a==b);}
    public override bool Equals(object obj){return obj is Vector2 && this==(Vector2)obj;}
    public override int GetHashCode(){return x.GetHashCode() ^ y.GetHashCode();}
 }
 $constants
 static class Time { public static int frameCount; public static float unscaledTime; }
 class ActiveItemAnswer {
 $model
 class Peer { public int assignedSlot=1; public Guid incarnationId; }
 enum SendResult {Sent,BufferConsumed,WouldBlock}
 class DrillTransitionContext {public bool LocalEntered=true;public Vector2 OriginalChestPosition;}
 class Pending {public byte flags=CorpseBlastRequestShoot,lineAimLow;}
 Dictionary<int,DrillTransitionContext> drillClientRooms=new Dictionary<int,DrillTransitionContext>();
 Dictionary<int,Guid> activeItemAnswerIncarnation=new Dictionary<int,Guid>();
 Dictionary<Guid,Dictionary<uint,ActiveItemAnswer>> activeItemAnswers=new Dictionary<Guid,Dictionary<uint,ActiveItemAnswer>>();
 Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
 List<KeyValuePair<uint,ActiveItemAnswer>> activeItemResendScratch=new List<KeyValuePair<uint,ActiveItemAnswer>>();
 ActiveItemAnswer.ResendBudget activeItemResendsLeft=new ActiveItemAnswer.ResendBudget();
 bool verboseLogs,HasManualPeer=true,ordinaryRejection,oldOwnResult;
 int manualPeer,activeItemAckRejected,activeItemAnswerGeneration,found,activeItemAnswerReacks,
 activeItemUseInvalid,activeItemResendCursor,activeItemAnswerResends,activeItemAnswerStaleIdentity,
 activeItemAnswerWouldBlock,activeItemUseUnprovenReplay,activeItemUseIndeterminate,activeItemUseDuplicates,
 activeItemUseReplays,applied,checks;
 string activeItemUseLastReplay;
 void LogBoth(string s){throw new Exception(s);}
 void SendWorldPacket(byte[] p,int peer){}
 SendResult TrySendWorldPacketToPeer(byte[] p,int peer){
    return Time.frameCount%2==0?SendResult.Sent:SendResult.WouldBlock;
 }
 $tick
 $send
 void Lookup(Guid incarnation,int ownerSlot,uint ordinal){
 $lookup
 found++;
 }
 void Replay(byte[] packet, byte[] replayedReceipt){
 byte profile=packet[24];int wireId=0;uint ordinal=1;float x=0,y=0;
 if(packet[25]>0){
 $replay
 applied++;
 }
 void Match(byte[] packet,Pending pending){
 bool terminal=true;byte profile=packet[24];
 $check
 checks++;
 }
 public static long Run(){
 var h=new R38B();Guid a=Guid.NewGuid(),b=Guid.NewGuid();
 var ans=new ActiveItemAnswer{ownerSlot=1,packet=new byte[28]};
 ans.consumers.Add(1);ans.consumerIncarnations[1]=a;
 h.peers[1]=new Peer{incarnationId=a};
 h.activeItemAnswerIncarnation[1]=a;
 h.activeItemAnswers[a]=new Dictionary<uint,ActiveItemAnswer>{{1,ans}};
 byte[] p=ans.packet,ack=new byte[28];
 p[5]=ack[6]=1;p[24]=ack[24]=ActiveProfileDrill;p[25]=ack[25]=1;ack[26]=128;
 h.Replay(p,null);
 if(h.applied!=0)throw new Exception("entry gate");
 h.drillClientRooms[1]=new DrillTransitionContext();
 h.Replay(p,null);h.drillClientRooms.Clear();
 if(h.applied!=1)throw new Exception("local entry");
 // A receipt from the previous floor must not confirm a new generation.
 h.activeItemAnswerGeneration=1;h.Lookup(a,1,1);
 if(h.activeItemAckRejected!=1 || h.found!=0)throw new Exception("generation fence");
 ans.generation=1;
 var pending=new Pending();
 byte[] corpse=new byte[28],receipt=new byte[28];
 corpse[5]=receipt[6]=1;corpse[24]=receipt[24]=ActiveProfileCorpseBlast;
 corpse[25]=receipt[25]=1;receipt[26]=ActiveItemRequestFlagsReceipt|CorpseBlastRequestShoot;
 long start=0;
 for(int i=0;i<11000;i++){
    if(i==1000)start=GC.GetAllocatedBytesForCurrentThread();
    Time.frameCount=i;Time.unscaledTime=i;
    h.activeItemResendsLeft.BeginFrame();
    h.ResendUnconfirmedActiveItemAnswers(i);
    h.Lookup(b,1,1);h.Lookup(a,1,1);
    h.Replay(p,ack);
    corpse[26]=0;h.Match(corpse,pending);h.Replay(corpse,receipt);
    corpse[26]=CorpseBlastRequestShoot;h.Match(corpse,pending);h.Replay(corpse,receipt);
 }
 long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
 if(h.activeItemAckRejected!=11001||h.found!=11000||h.activeItemAnswers.Count!=1)throw new Exception("binding");
 if(h.activeItemAnswerReacks!=22000||h.activeItemUseInvalid!=11000||h.applied!=1||h.checks!=11000)throw new Exception("receipt");
 if(h.activeItemAnswerWouldBlock!=5500||h.activeItemAnswerResends!=5500||bytes!=0)throw new Exception("retry bytes="+bytes);
 return bytes;
 }
}
"@
"PASS R38B binding, drill, flags, scheduled retry; 10000 iterations; $([R38B]::Run()) B; 0 failures"
