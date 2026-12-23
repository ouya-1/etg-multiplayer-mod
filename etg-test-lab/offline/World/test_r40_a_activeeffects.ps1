#requires -Version 7
$ErrorActionPreference='Stop'

# Compile unmodified members of their declaring types. Only Unity, catalog and
# transport boundaries are replaced; no game binary, socket or disk output.
$src = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../src')).ProviderPath
foreach ($assembly in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$assembly.dll")
}
$leaves = @{}
foreach ($f in Get-ChildItem -LiteralPath $src -File -Filter '*.cs' -Recurse) {
    if ($leaves.ContainsKey($f.Name)) { throw "Ambiguous source: $($f.Name)" }
    $leaves[$f.Name] = $f.FullName
}
$trees = @{}
function Members($file,$owner,[string[]]$names) {
    $leaf = "EtgMultiplayer$file.cs"
    if (!$trees.ContainsKey($leaf)) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($leaves[$leaf]))
        $trees[$leaf] = $tree.GetRoot()
        if ($trees[$leaf].ContainsDiagnostics) {throw "Invalid source: $leaf"}
    }
    $types = @($trees[$leaf].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $owner })
    if (!$types.Count) {throw "Missing declaring type: $leaf/$owner"}
    $seen = @{}
    foreach ($name in $names) {
        $hits = @($types | ForEach-Object { $_.Members } | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name) })
        if ($hits.Count -ne 1) {throw "Expected one member: $leaf/$owner/$name; found $($hits.Count)"}
        if (!$seen.ContainsKey($hits[0].SpanStart)) {$seen[$hits[0].SpanStart]=$true; $hits[0].ToFullString()}
    }
}
$plugin='EtgMultiplayerPlugin'
$code = @"
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using UnityEngine;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using ActiveItemAnswer = EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemAnswer;
using PendingActiveItemRequest = EtgMultiplayer.EtgMultiplayerPlugin.PendingActiveItemRequest;
using V = EtgMultiplayer.EtgMultiplayerPlugin.AuthorityValues;
using Limits = EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemProtocolLimits;
$([IO.File]::ReadAllText($leaves['ActiveItemWire.cs']))
namespace UnityEngine { class Vector2 { public static Vector2 zero; public float x,y; public int ToIntVector2(){return 1;} } }
namespace EtgMultiplayer {
class Time {public static float unscaledTime;}
class RoomHandler {
 public enum ActiveEnemyType{RoomClear}
 public bool HasActiveEnemies(ActiveEnemyType x){return true;}
 public bool EverHadEnemies;
 public class Area {public string PrototypeRoomName;} public Area area;
}
class GameManager {
 public static GameManager Instance=new GameManager();
 public GameManager Dungeon,data; public RoomHandler room,Entrance; public Action hook;
 public RoomHandler GetAbsoluteRoomFromPosition(int p){if(hook!=null)hook();return room;}
}
class PlayerController {public enum EscapeSealedRoomStyle{TELEPORTER,ESCAPE_SPIN}}
class Projectile {public void DieInAir(){}}
struct PeerHandle {}
class Map {public int ToWirePickupId(int id){return id+1;}}
static class ParticipantIdentityFlow { $(Members Identity ParticipantIdentityFlow ProtocolRevision) }
static class WireProtocol { $(Members Protocol WireProtocol Revision,MaxPeers) }
class ActiveUseLedgerCore { $(Members ActiveUseLedgerCore ActiveUseLedgerCore lastActiveItemRequestPacket,RecordRequest) }
class EtgMultiplayerActiveEffectsState {
 $(Members ActiveEffectsState EtgMultiplayerActiveEffectsState activeItemAnswerGeneration,activeItemAnswers,activeItemAnswerOrder,activeItemAnswerIncarnation,activeItemEscapeWorldHalves,activeItemEscapeProjectilesCleared,activeItemRopeWorldHalves,activeItemAnswerEvicted,activeItemAckPackets,activeItemAckOrder,activeItemAckReclaims,activeItemAnswerConfirmationsSent,activeUseLedger,lastActiveItemRequestByProfile)
}
class ActiveItemWorldFlow {
 $(Members ActiveEffectWorld ActiveItemWorldFlow HostEscapeWorldHalf,HostRopeWorldHalf,RopeOwnerCurrent,AwaitRopeArrival,RoomName)
}
class ActiveItemAuthorityFlow {
 $(Members ActiveEffectAuthority ActiveItemAuthorityFlow TryPeerBySlot,EnsureActiveItemAnswerRoom,PruneActiveItemAnswerOrder)
}
class ActiveItemProtocolFlow {
 $(Members ActiveEffectProtocol ActiveItemProtocolFlow SendActiveItemReceipt,ActiveItemAckLookup,RememberActiveItemAck,ActiveItemWireId,BuildActiveItemRequest)
}
public class EtgMultiplayerPlugin {
 $(Members ActiveEffects $plugin activeEffectsState,HostEscapeWorldHalf,HostRopeWorldHalf,ActiveWorldTryPose,ActiveWorldIdentityAdmitted,ActiveEffectWord,ActiveItemAnswerCapacityPerSlot,ActiveItemUseDatagramSize,ActiveItemProfileOffset,ActiveItemRequestFlagsOffset,ActiveItemRequestFlagsReceipt,ActiveProfileGoopLine,ActiveItemAckCapacityPerSlot,MsgActiveItemUse)
 $(Members ItemSustainedTxns $plugin AuthorityState,AuthorityPeerView,AuthorityPeers,AuthoritySessionStarted,AuthoritySessionEpoch,AuthorityTryCoopPosition)
 $(Members ActiveEffectFeedback $plugin SendActiveItemReceipt,ActiveItemAckLookup,PutActiveItemFields,ProtocolSlot,ProtocolHasHost)
 $(Members TeleporterPrototype $plugin teleporterUses,ConfirmTeleporterMovement)
 $(Members Mod $plugin Magic)
 $(Members SessionAuthorityAccess $plugin ProtocolRevision)
 internal static class AuthorityValues {
 $(Members ItemSustainedTxns AuthorityValues ActiveItemAnswerCapacityPerSlot,ActiveItemUseDatagramSize,ActiveItemProfileOffset,ActiveItemRequestFlagsOffset,ActiveItemRequestFlagsReceipt,ActiveProfileGoopLine,ProtocolRevision,MsgActiveItemUse)
 }
 internal static class ActiveItemProtocolLimits {
 $(Members ActiveEffectFeedback ActiveItemProtocolLimits ActiveItemAckCapacityPerSlot)
 }
 internal class ActiveItemAnswer {
 $(Members ItemSustainedTxns ActiveItemAnswer confirmed,ownerAcked,escapeWorldPending)
 }
 internal class PendingActiveItemRequest {
 $(Members ActiveEffectFeedback PendingActiveItemRequest itemId,ordinal,profile,point,flags,lineAimLow)
 }
 internal class TeleporterUse { $(Members TeleporterPrototype TeleporterUse Moved) }
 internal class Peer { public Guid incarnationId=Guid.NewGuid(); public uint originBinding=12; public int assignedSlot=1; }
 Peer owner=new Peer();
 Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
 Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
 bool RemoteIdentityAdmitted(int s,uint b,Peer p){return p.originBinding==b;}
 byte mySlot=1; bool HasManualPeer=true; internal bool AuthorityIsClient=true;
 internal Map ProtocolItems = new Map();
 internal void ProtocolSendToHost(byte[] p){ sent++;receipt=p;if(sendHook!=null)sendHook(); }
 int sent,callbacks,reads;static int resets;
 byte[] receipt;Action sendHook;
 bool sessionStarted=true;uint sessionEpoch;
 Vector2 pos=new Vector2();
 bool TryCoopPosition(int s,out Vector2 at){reads++;at=pos;return true;}
 internal static void EscapeWorldReset(RoomHandler r,PlayerController.EscapeSealedRoomStyle s){resets++;}
 internal static ReadOnlyCollection<Projectile> EscapeWorldProjectiles(RoomHandler r,PlayerController.EscapeSealedRoomStyle s){
  return new List<Projectile>{new Projectile()}.AsReadOnly();
 }
 internal void AuthorityLogBoth(string s){}
 static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
 void Test(){
  var activeItemAnswers=AuthorityState.activeItemAnswers;
  var activeItemAnswerIncarnation=AuthorityState.activeItemAnswerIncarnation;
  peers[new PeerHandle()]=owner;
  var pending=new PendingActiveItemRequest{ordinal=1,itemId=36,profile=11,flags=4,point=new Vector2{x=1,y=-2}};
  var other=new EtgMultiplayerPlugin(); Check(!ReferenceEquals(other.AuthorityState,AuthorityState),"separate owners");
  var g=GameManager.Instance;g.Dungeon=g.data=g;
  var from=new RoomHandler();var to=new RoomHandler();g.room=from;
  var id=owner.incarnationId;
  activeItemAnswerIncarnation[1]=id;
  remotePlayers[1]=new Peer();
  var answer=new ActiveItemAnswer{escapeWorldPending=true};
  var table=new Dictionary<uint,ActiveItemAnswer>();
  activeItemAnswers[id]=table;
  var host=HostEscapeWorldHalf(from,to,1,1,delegate{callbacks++;});
  Check(host.MoveNext(),"start");
  table[1]=answer;
  var use=new TeleporterUse();teleporterUses[1]=use;
  var client=ConfirmTeleporterMovement(pending,use);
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
  Check(!HostRopeWorldHalf(from,to,1,2).MoveNext() && AuthorityState.activeItemRopeWorldHalves==1,"valid rope");
  Time.unscaledTime=180;g.room=from;
  use.Moved=true;
  Check(!client.MoveNext() && sent==1 && host.MoveNext(),"receipt delayed");
  byte[] expected={0x45,0x54,0x47,0x4d,0x5b,1,1,255,37,0,0,0,1,0,0,0,0,0,128,63,0,0,0,192,11,1,132,0};
  Check(receipt.Length==expected.Length,"receipt length");
  for(int j=0;j<expected.Length;j++)Check(receipt[j]==expected[j],"receipt byte "+j);
  Check(ActiveItemAckLookup(1,1)==receipt && other.ActiveItemAckLookup(1,1)==null && ActiveItemAckLookup(2,1)==null,"receipt owner");
  answer.ownerAcked=true;
  Check(!host.MoveNext() && !host.MoveNext() && !answer.escapeWorldPending && callbacks==1
   && resets==2 && AuthorityState.activeItemEscapeProjectilesCleared==1 && AuthorityState.activeItemEscapeWorldHalves==1,"once");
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
  pending.ordinal=2;teleporterUses[2]=use;
  sendHook=delegate{teleporterUses[2]=replacement;};
  client=ConfirmTeleporterMovement(pending,use);
  Check(!client.MoveNext() && teleporterUses[2]==replacement && sent==2,"send rebind");
  answer.escapeWorldPending=true;
  host=HostEscapeWorldHalf(from,to,1,1);
  Check(host.MoveNext(),"start cancelled");
  activeItemAnswers.Remove(id);
  Check(!host.MoveNext() && resets==3,"ledger cancelled");
  var full=new Dictionary<uint,ActiveItemAnswer>();var order=new Queue<uint>();
  AuthorityState.activeItemAnswerOrder[id]=order;
  for(uint j=1;j<=32;j++){full[j]=new ActiveItemAnswer{confirmed=j!=1,escapeWorldPending=true};order.Enqueue(j);}
  full[1].escapeWorldPending=false;
  Check(!ActiveItemAuthorityFlow.EnsureActiveItemAnswerRoom(this,id,full) && full.Count==32,"unconfirmed or pending not evictable");
  full[3].escapeWorldPending=false;full[4].escapeWorldPending=false;
  Check(ActiveItemAuthorityFlow.EnsureActiveItemAnswerRoom(this,id,full) && !full.ContainsKey(3) && full.ContainsKey(1) && full.ContainsKey(2) && full.ContainsKey(4) && order.Count==31 && !order.Contains(3),"oldest confirmed and settled");
  Console.WriteLine("PASS receipt 28 byte differential; instance/slot separation; protected ledger eviction");
  Console.WriteLine("PASS delayed teleport/receipt, cancellation, rope identity and binding; 0 failures; 10000 warm iterations: "+bytes+" B");
 }
 public static void Run(){new EtgMultiplayerPlugin().Test();}
}
}
"@
Add-Type -CompilerOptions '/langversion:5','/nowarn:0649' -TypeDefinition $code
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
