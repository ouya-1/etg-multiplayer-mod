#requires -Version 7
$ErrorActionPreference='Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

function Slice($s,$a,$b){
    $i=$s.IndexOf($a)
    $j=$s.IndexOf($b,$i)
    if ($i -lt 0 -or $j -lt 0){throw $a}
    $s.Substring($i,$j-$i)
}
$a = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain ActiveEffects
$t=Get-Content -Raw (Resolve-EtgmSrc ((Join-Path $PSScriptRoot '../../..')) 'EtgMultiplayerTeleporterPrototype.cs')
if (!$a.Contains('!pair.Value.confirmed || pair.Value.escapeWorldPending')){throw 'pending answer eviction'}
$escape=Slice $a 'private IEnumerator HostEscapeWorldHalf(' "// The initiator's own body"
$rope=Slice $a 'private IEnumerator HostRopeWorldHalf(' "// The initiator's own body"
$confirm=Slice $t 'private IEnumerator ConfirmTeleporterMovement(' 'public static bool TeleporterCooldownPrefix('
Add-Type -CompilerOptions '/langversion:5','/nowarn:0649' -TypeDefinition @"
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
public class R40A {
 static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
 class Peer {public Guid incarnationId=Guid.NewGuid(); public uint originBinding=12;}
 Peer owner=new Peer();
 Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
 Dictionary<int,Guid> activeItemAnswerIncarnation=new Dictionary<int,Guid>();
 bool TryPeerBySlot(int s,out Peer p){p=owner;return p!=null;}
 bool RemoteIdentityAdmitted(int s,uint b,Peer p){return p.originBinding==b;}
 class PendingActiveItemRequest {public uint ordinal=1;}
 class TeleporterUse {public bool Moved;}
 Dictionary<uint,TeleporterUse> teleporterUses=new Dictionary<uint,TeleporterUse>();
 int mySlot=1,sent; bool HasManualPeer=true;
 byte[] receipt;
 Action sendHook;
 void SendActiveItemReceipt(PendingActiveItemRequest p,byte k){
  sent++;receipt=new byte[]{k};
  if(sendHook!=null)sendHook();
 }
 byte[] ActiveItemAckLookup(int s,uint o){return receipt;}
 class ActiveItemAnswer {public bool escapeWorldPending=true,ownerAcked;}
 Dictionary<Guid,Dictionary<uint,ActiveItemAnswer>> activeItemAnswers=new Dictionary<Guid,Dictionary<uint,ActiveItemAnswer>>();
 int activeItemAnswerGeneration,resets,activeItemEscapeWorldHalves,activeItemEscapeProjectilesCleared,activeItemRopeWorldHalves,callbacks,reads;
 bool sessionStarted=true;
 uint sessionEpoch;
 class Time {public static float unscaledTime;}
 class Vector2 {public static Vector2 zero;public int ToIntVector2(){return 1;}}
 Vector2 pos=new Vector2();
 bool TryCoopPosition(int s,out Vector2 at){reads++;at=pos;return true;}
 class RoomHandler {
  public enum ActiveEnemyType{RoomClear}
  public bool HasActiveEnemies(ActiveEnemyType x){return true;}
  public bool EverHadEnemies;
 }
 class GameManager {
  public static GameManager Instance=new GameManager();
  public GameManager Dungeon,data;
  public RoomHandler room,Entrance;
  public Action hook;
  public RoomHandler GetAbsoluteRoomFromPosition(int p){if(hook!=null)hook();return room;}
 }
 class PlayerController {public enum EscapeSealedRoomStyle{TELEPORTER,ESCAPE_SPIN}}
 void EscapeWorldReset(RoomHandler r,PlayerController.EscapeSealedRoomStyle s){resets++;}
 class Projectile {public void DieInAir(){}}
 ReadOnlyCollection<Projectile> EscapeWorldProjectiles(RoomHandler r,PlayerController.EscapeSealedRoomStyle s){
  return new List<Projectile>{new Projectile()}.AsReadOnly();
 }
 string RoomName(RoomHandler r){return "";}
 void LogBoth(string s){}
 $escape
 $rope
 $confirm
 void Test(){
  var g=GameManager.Instance;g.Dungeon=g.data=g;
  var from=new RoomHandler();var to=new RoomHandler();g.room=from;
  var id=owner.incarnationId;
  activeItemAnswerIncarnation[1]=id;
  remotePlayers[1]=new Peer();
  var answer=new ActiveItemAnswer();
  var table=new Dictionary<uint,ActiveItemAnswer>();
  activeItemAnswers[id]=table;
  var host=HostEscapeWorldHalf(from,to,1,1,delegate{callbacks++;});
  Check(host.MoveNext(),"start");
  table[1]=answer;
  var use=new TeleporterUse();teleporterUses[1]=use;
  var client=ConfirmTeleporterMovement(new PendingActiveItemRequest(),use);
  Time.unscaledTime=90;
  var rope=HostRopeWorldHalf(from,to,1,2);
  long bytes=0;
  for(int pass=0;pass<2;pass++){
   long start=GC.GetAllocatedBytesForCurrentThread();
   for(int i=0;i<10000;i++)Check(host.MoveNext() && client.MoveNext() && rope.MoveNext(),"waiting");
   bytes=GC.GetAllocatedBytesForCurrentThread()-start;
  }
  Check(bytes==0 && resets==0 && sent==0,"warm bytes "+bytes);
  g.room=to;Check(host.MoveNext() && answer.escapeWorldPending,"arrival");
  int before=reads;
  owner.originBinding++;
  Check(!rope.MoveNext() && reads==before && resets==0,"binding");
  owner.originBinding--;
  rope=HostRopeWorldHalf(from,to,1,2);
  owner.incarnationId=Guid.NewGuid();
  Check(!rope.MoveNext() && reads==before,"incarnation");
  owner.incarnationId=id;
  rope=HostRopeWorldHalf(from,to,1,2);
  g.hook=delegate{remotePlayers[1].originBinding++;};
  Check(!rope.MoveNext() && resets==0,"pose switched before reset");
  g.hook=null;remotePlayers[1].originBinding--;
  Check(!HostRopeWorldHalf(from,to,1,2).MoveNext() && activeItemRopeWorldHalves==1,"valid rope");
  Time.unscaledTime=180;g.room=from;
  use.Moved=true;
  Check(!client.MoveNext() && sent==1 && host.MoveNext(),"receipt delayed");
  answer.ownerAcked=true;
  Check(!host.MoveNext() && !host.MoveNext() && !answer.escapeWorldPending && callbacks==1
   && resets==2 && activeItemEscapeProjectilesCleared==1 && activeItemEscapeWorldHalves==1,"once");
  answer.escapeWorldPending=true;
  host=HostEscapeWorldHalf(from,to,1,1);
  Check(host.MoveNext(),"cancel start");
  activeItemAnswers[id]=new Dictionary<uint,ActiveItemAnswer>{{1,answer}};g.room=to;
  Check(!host.MoveNext() && resets==2,"ledger replaced");
  host=HostEscapeWorldHalf(from,to,1,1);
  Check(host.MoveNext(),"receipt first start");
  g.room=from;
  Check(host.MoveNext() && answer.escapeWorldPending,"receipt alone");
  g.data=null;
  Check(host.MoveNext() && answer.escapeWorldPending,"temporarily unavailable world");
  g.data=g;g.room=to;
  Check(!host.MoveNext() && resets==3 && !answer.escapeWorldPending,"receipt first completion");
  var replacement=new TeleporterUse();
  teleporterUses[1]=use;
  sendHook=delegate{teleporterUses[1]=replacement;};
  client=ConfirmTeleporterMovement(new PendingActiveItemRequest(),use);
  Check(!client.MoveNext() && teleporterUses[1]==replacement,"send rebind");
  answer.escapeWorldPending=true;
  host=HostEscapeWorldHalf(from,to,1,1);
  Check(host.MoveNext(),"start cancelled");
  activeItemAnswers.Remove(id);
  Check(!host.MoveNext() && resets==3,"ledger cancelled");
  Console.WriteLine("PASS delayed teleport/receipt, cancellation, rope identity and binding; 0 failures; 10000 warm iterations: "+bytes+" B");
 }
 public static void Run(){new R40A().Test();}
}
"@
[R40A]::Run()
