#requires -Version 7.0
$ErrorActionPreference='Stop'
$src=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../src')).Path
$files=@(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs' | ForEach-Object FullName)
$refs=@([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)+@(Get-ChildItem (Join-Path $PSHOME ref) -Filter '*.dll' | ForEach-Object FullName)
$opt='/langversion:5','/nowarn:0169,0414,0649,1701,1702'
Add-Type -CompilerOptions $opt -ReferencedAssemblies $refs -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W1102Audit {
 const string Owner="runIdentityHello",Core="RunIdentityHelloStateCore";
 static void Check(bool b,string message){if(!b)throw new Exception(message);}
 static string Flat(SyntaxNode n){return String.Concat(n.DescendantTokens().Select(t=>t.Text));}
 static string Type(SyntaxNode n){var t=n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();return t==null?"":t.Identifier.ValueText;}
 static bool Writing(IdentifierNameSyntax i){
  SyntaxNode x=i;
  if(i.Parent is MemberAccessExpressionSyntax&&((MemberAccessExpressionSyntax)i.Parent).Name==i)x=i.Parent;
  while(x.Parent is ParenthesizedExpressionSyntax)x=x.Parent;
  var a=x.Parent as AssignmentExpressionSyntax;if(a!=null&&a.Left==x)return true;
  var arg=x.Parent as ArgumentSyntax;if(arg!=null&&arg.RefKindKeyword.RawKind!=0)return true;
  return x.Parent.IsKind(SyntaxKind.PreIncrementExpression)||x.Parent.IsKind(SyntaxKind.PreDecrementExpression)||
   x.Parent.IsKind(SyntaxKind.PostIncrementExpression)||x.Parent.IsKind(SyntaxKind.PostDecrementExpression)||
   x.Parent.IsKind(SyntaxKind.AddressOfExpression);
 }
 static void Scan(SyntaxNode root,string file,List<string> ops,List<string> readers){
  foreach(var i in root.DescendantNodes().OfType<IdentifierNameSyntax>()){
   string n=i.Identifier.ValueText;
   if(n=="remainingHelloSeconds"||n=="activeGameplayRun"){Check(Type(i)==Core,"external raw state "+i.GetLocation().GetLineSpan());continue;}
   Check(n!="helloTimer","legacy hello field");
   if(n=="runId"){
    bool qualified=i.Parent is MemberAccessExpressionSyntax&&((MemberAccessExpressionSyntax)i.Parent).Name==i;
    // These are unrelated bare parameters or the independent MidRunCatchUpState field, not the plugin identity.
    if(!qualified && Type(i)!="EtgMultiplayerPlugin" &&
      (file=="EtgMultiplayerSharedKeysCore.cs"||file=="EtgMultiplayerBlankBossCapCore.cs"||file=="EtgMultiplayerMidRunCatchUpState.cs"||file=="EtgMultiplayerRecoveryReadiness.cs"))continue;
    Check(!Writing(i),"external runId write/ref/out: "+i.GetLocation().GetLineSpan());readers.Add(file);
   }
   if(n!=Owner)continue;
   var portView=i.Ancestors().OfType<PropertyDeclarationSyntax>().FirstOrDefault();
   if(file=="EtgMultiplayerSessionAuthorityAccess.cs"&&Type(i)=="ParticipantIdentityPort"&&portView!=null&&
      Flat(portView)=="internalEtgMultiplayer.RunIdentityHelloStateCorerunIdentityHello{get{returnowner.runIdentityHello;}}")continue;
   ExpressionSyntax receiver=i;
   var qualifiedOwner=i.Parent as MemberAccessExpressionSyntax;
   if(qualifiedOwner!=null&&qualifiedOwner.Name==i)receiver=qualifiedOwner;
   var m=receiver.Parent as MemberAccessExpressionSyntax;
   Check(m!=null&&m.Expression==receiver,"owner escaped/passed/replaced");
   if(m.Name.Identifier.ValueText=="RunId"){
    var p=i.Ancestors().OfType<PropertyDeclarationSyntax>().FirstOrDefault();
    Check(p!=null&&Flat(p)=="privateSystem.GuidrunId{get{returnrunIdentityHello.RunId;}}","getter only");continue;
   }
   var call=m.Parent as InvocationExpressionSyntax;var method=i.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
   Check(call!=null&&call.Expression==m&&method!=null,"mutable or non-command owner access");
   string command=Flat(call);
   if(command.StartsWith("port.",StringComparison.Ordinal)){
    Check(file=="EtgMultiplayerIdentity.cs"&&Type(i)=="ParticipantIdentityFlow"&&method.Identifier.ValueText=="TickParticipantHello","unexpected identity port command");
    command=command.Replace("port.","");
   }
   ops.Add(method.Identifier.ValueText+":"+command);
  }
 }
 static void Ordered(string body,params string[] parts){int at=0;foreach(var s in parts){int n=body.IndexOf(s,at,StringComparison.Ordinal);Check(n>=0,"missing/out of order: "+s);at=n+s.Length;}}
 public static string[] Run(string[] files){
  var ops=new List<string>();var readers=new List<string>();var body=new Dictionary<string,string>();
  var pieces=new List<string>();string coreCode=null,codecCode=null,reserveEntry=null;int raw=0,owners=0,cores=0,aliases=0;
  var opts=new CSharpParseOptions(LanguageVersion.CSharp5);
  foreach(string f in files){
   var r=CSharpSyntaxTree.ParseText(File.ReadAllText(f),opts,f).GetRoot();var file=Path.GetFileName(f);
   Scan(r,file,ops,readers);
   foreach(var c in r.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(c=>c.Identifier.ValueText==Core)){
    var ns=c.Parent as NamespaceDeclarationSyntax;
    Check(ns!=null&&ns.Parent is CompilationUnitSyntax&&ns.Name.ToString()=="EtgMultiplayer"&&c.Modifiers.ToString()=="internal sealed","namespace-level internal sealed core");
    Check(file=="EtgMultiplayerRunIdentityHelloStateCore.cs"&&!r.DescendantNodes().OfType<TypeDeclarationSyntax>().Any(t=>t.Identifier.ValueText=="EtgMultiplayerPlugin"),"no plugin partial in core file");
    Check(c.Members.Count==8&&c.Members.OfType<PropertyDeclarationSyntax>().All(p=>Flat(p)=="internalGuidRunId{get{returnactiveGameplayRun;}}"),"only immutable getter");
    Check(c.Members.OfType<MethodDeclarationSyntax>().All(m=>(m.ReturnType.ToString()=="void"||m.ReturnType.ToString()=="bool")&&m.ParameterList.Parameters.All(p=>p.Modifiers.Count==0)),"raw escape/ref/out");cores++;coreCode=c.ToFullString();
   }
   foreach(var c in r.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(c=>c.Identifier.ValueText=="ClientJournalCodecPolicy")){
    var ns=c.Parent as NamespaceDeclarationSyntax;
    Check(codecCode==null&&file=="EtgMultiplayerRecoveryJournal.cs"&&ns!=null&&ns.Parent is CompilationUnitSyntax&&
      ns.Name.ToString()=="EtgMultiplayer"&&c.Modifiers.ToString()=="internal static","standalone journal policy");
    var reserve=c.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="Reserve");
    codecCode=c.WithMembers(SyntaxFactory.SingletonList<MemberDeclarationSyntax>(reserve)).ToString();
   }
   foreach(var field in r.DescendantNodes().OfType<FieldDeclarationSyntax>())foreach(var v in field.Declaration.Variables){
    string n=v.Identifier.ValueText;if(n=="remainingHelloSeconds"||n=="activeGameplayRun"){
     Check(Type(field)==Core&&Flat(field)==("private"+(n=="remainingHelloSeconds"?"float":"Guid")+n+";"),"private raw storage");raw++;
    }
    if(n==Owner){Check(Flat(field)=="privatereadonly"+Core+Owner+"=new"+Core+"();"&&Type(field)=="EtgMultiplayerPlugin"&&file=="EtgMultiplayerSessionAuthorityAccess.cs","owner lifetime and identity location");owners++;pieces.Add(field.ToFullString());}
    Check(n!="helloTimer"&&!(n=="runId"&&Type(field)=="EtgMultiplayerPlugin"),"old plugin storage");
   }
   foreach(var p in r.DescendantNodes().OfType<PropertyDeclarationSyntax>().Where(p=>p.Identifier.ValueText=="runId"&&Type(p)=="EtgMultiplayerPlugin")){
    Check(Flat(p)=="privateSystem.GuidrunId{get{returnrunIdentityHello.RunId;}}","run getter");aliases++;pieces.Add(p.ToFullString());
   }
   foreach(var m in r.DescendantNodes().OfType<MethodDeclarationSyntax>()){
    string n=m.Identifier.ValueText;if(n=="GameplayRunId"){pieces.Add(m.ToFullString());}
    if(n=="TickParticipantHello"&&Type(m)=="ParticipantIdentityFlow"){
      body[n]=Flat(m).Replace("port.","").Replace("LocalContentFingerprint(port)","LocalContentFingerprint()");
    }
    if(n=="TickParticipantHello"&&Type(m)=="EtgMultiplayerPlugin"){
      Check(Flat(m.Body)=="{EtgMultiplayer.ParticipantIdentityFlow.TickParticipantHello(newParticipantIdentityPort(this),dt);}","exact hello host forwarder");
      pieces.Add(m.ToFullString());
    }
    if(n=="GameplayRunId")Check(file=="EtgMultiplayerFloors.cs"&&Flat(m.ReturnType)=="Guid"&&m.Modifiers.ToString()=="internal"&&m.ParameterList.Parameters.Count==0,"narrow floors read");
    if(n=="Clear"&&Type(m)=="GameplayRunBranchIdentityCore")body["branchClear"]=Flat(m.Body);
    if(n=="CaptureClientJournal"&&Type(m)=="EtgMultiplayerPlugin"&&file=="EtgMultiplayerRecoveryCompletion.cs")body.Add("journalCapture",Flat(m.Body));
    if(n=="CaptureActiveItemOrdinalReservation"&&Type(m)=="EtgMultiplayerPlugin"){
     Check(reserveEntry==null&&file=="EtgMultiplayerRecoveryCompletion.cs"&&Flat(m.Body)=="{uintdurable=DurableActiveItemOrdinal();returnClientJournalCodecPolicy.Reserve(durable,activeEffectsState.activeItemUseOrdinal);}","capture forwards the two live ordinals");
     reserveEntry=m.ToFullString();
    }
    if(new[]{"StartSession","BeginHostContinuation","ApplyRecoveryFloor","ResetLocalSessionState"}.Contains(n)&&Type(m)=="EtgMultiplayerPlugin")body[n]=Flat(m);
   }
  }
  Check(owners==1&&cores==1&&raw==2&&aliases==1&&pieces.Count==4&&coreCode!=null,"core/owner/getter/projection");
  var expected=new List<string>();
  foreach(string m in new[]{"TickParticipantHello","ResetCurrentClientForReconnect","ResetUnstartedClientForRebind","BeginClientConnection","CompleteSteamClientBinding","BeginSteamClientSession","TickSteamReconnect"})expected.Add(m+":runIdentityHello.RequestImmediateHello()");
  expected.Add("Restored:plugin.runIdentityHello.RequestImmediateHello()");
  foreach(string m in new[]{"StartSession","BeginHostContinuation","ApplyRecoveryFloor"})expected.Add(m+":runIdentityHello.BindGameplayRun(this)");
  expected.Add("ResetLocalSessionState:runIdentityHello.LeaveRun()");
  expected.Add("TickParticipantHello:runIdentityHello.TryBeginHello(PeerSendable(manualPeer),dt)");
  expected.Add("TickParticipantHello:runIdentityHello.DeferForMissingFingerprint()");
  Check(ops.OrderBy(x=>x).SequenceEqual(expected.OrderBy(x=>x)),"command call sites: "+String.Join(";",ops));
  var counts=readers.GroupBy(x=>x).OrderBy(g=>g.Key).Select(g=>g.Key.Replace("EtgMultiplayer","").Replace(".cs","")+":"+g.Count()).ToArray();
  string observed=String.Join(",",counts);
  Check(observed=="BlankBossCap:11,GhostEquipment:1,HostContinuation:2,Identity:1,ModSessionFloorBridge:5,Reconnect:4,RecoveryCompletion:2,RecoveryState:2,SessionAuthorityAccess:1,SharedKeys:2","getter reader inventory: "+observed);
  // The codec is now standalone; the same host captures and rechecks the identity across native callbacks.
  Ordered(body["journalCapture"],"wire=wireSessionId,run=runId;","CaptureCrestRecoveryInventory(","journal.activeItemUseOrdinal=CaptureActiveItemOrdinalReservation();","wireSessionId==wire&&runId==run");
  Check(codecCode!=null&&reserveEntry!=null,"journal policy/host projection");
  Check(body["branchClear"]=="{runBranchId=Guid.Empty;}","branch clear must still reset the stored Guid");
  Ordered(body["StartSession"],"sessionAuthority.InstallEpoch(","EnsureWireSession();","runIdentityHello.BindGameplayRun(this);","gameplayRunBranchIdentity.Clear();","ResetSharedKeysForNewRun();","ResetBlankBossCapForNewRun();");
  Ordered(body["BeginHostContinuation"],"sessionAuthority.InstallEpoch(epoch);","EnsureWireSession();","runIdentityHello.BindGameplayRun(this);","ResetBlankBossCapForNewRun();","migrated.ResetForNewRun(runId,","ImportSharedKeyCheckpoint(");
  Ordered(body["ApplyRecoveryFloor"],"sessionAuthority.AcceptClientEpoch(floor.epoch);","runIdentityHello.BindGameplayRun(this);","ResetSharedKeysForNewRun();","ResetBlankBossCapForNewRun();");
  Ordered(body["ResetLocalSessionState"],"sessionAuthority.LeaveSessionFlags();","runIdentityHello.LeaveRun();","ResetSharedKeysForNewRun();","ResetBlankBossCapForNewRun();");
  Ordered(body["TickParticipantHello"],"runIdentityHello.RequestImmediateHello();","runIdentityHello.TryBeginHello(PeerSendable(manualPeer),dt)","LocalContentFingerprint();","if(content==0u){runIdentityHello.DeferForMissingFingerprint();","SendTo(packet,manualPeer);");
  int negatives=0;
  foreach(string bad in new[]{"runId=Guid.Empty;","p.runId++;","M(ref p.runId);","M(out runId);","p.activeGameplayRun=id;","M(ref remainingHelloSeconds);","var x=runIdentityHello;","runIdentityHello=null;","var x=p.runIdentityHello;","M(ref p.runIdentityHello);"}){
   bool rejected=false;try{Scan(CSharpSyntaxTree.ParseText("class EtgMultiplayerPlugin{void X(){"+bad+"}}",opts).GetRoot(),"mutation",new List<string>(),new List<string>());}catch(Exception){rejected=true;}Check(rejected,"negative escaped "+bad);negatives++;
  }
  Console.WriteLine("Roslyn all src: "+files.Length+" files; 2 raw fields / 1 private readonly owner; 14 outside commands; "+readers.Count+" getter reads: "+observed+"; outside writes/ref/out/escapes=0; negatives="+negatives);
  return new[]{coreCode+"\n"+codecCode,String.Join("\n",pieces)+"\n"+reserveEntry};
 }
}
'@
$core,$members=[W1102Audit]::Run($files)
. (Join-Path $PSScriptRoot '../../support/t3/Session/HighLockSources.ps1') $src
$identityPort = Get-T3Member SessionAuthorityAccess ParticipantIdentityPort
$portMembers = foreach ($name in ('owner ParticipantIdentityPort participantId connectionProcessId admissionAttemptId contentManifestHeldBack
  contentManifestDeferred contentManifestMatches IsClient hosting TransportReady contentGateReadyLogged sinceLastRx connectionRetryTimer
  PeerTimeout connectionRetryCount PacketSize mySlot MsgReject RejectReasonProtocol RejectReasonContentManifest manualPeer link wireAdmission
  runIdentityHello pickupWireMap identityTailState LogBoth BuildPacket PeerSendable SendTo' -split '\s+')) {
    (Get-T3Node $identityPort $name ParticipantIdentityPort).ToString()
}
$gate = Get-T3Member Identity HandleParticipantHello ParticipantIdentityFlow
$throughManifest = Get-T3Span $gate.Body.Statements[0] (Get-T3Statement $gate 'port.contentManifestMatches++;')
$proj=@"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
namespace UnityEngine {
    struct Vector3 { internal float x,y,z; internal static Vector3 zero; }
    static class Mathf { internal static float Min(float left,float right){return Math.Min(left,right);} }
}
namespace EtgMultiplayer {
$core
$(Get-T3Members ProjectileWire ProjectileWire '')
$(Get-T3Members PacketSlice PacketSlice '')
$(Get-T3Members PacketInput PacketInput '')
$(Get-T3Members TeamEntryWire TeamEntryWire '')
$(Get-T3Members CompatCatalogHello CompatCatalogHello '')
$(Get-T3Members WireSessionAdmissionIdentityCore WireSessionAdmissionIdentityCore '')
static class WireProtocol { $(Get-T3Members Protocol 'Magic Revision CompatibilityRevision BasePacketSize DatagramBudget' WireProtocol) }
static class ContentManifest {
    $(Get-T3Members ProjectileDescriptor 'HelloFingerprintOffset HelloAttemptOffset HelloCompatibilityOffset HelloSize IsHelloShape' ContentManifest)
}
static class EnvelopeCodec { $(Get-T3Members Protocol ReadGuid EnvelopeCodec) }
enum LinkState { Connecting,Connected }
class PeerHandle {}
class CompatPickupWireMap { internal ulong CatalogStamp=0x7654321012345678UL, LayoutStamp=0xfedcba9801234567UL; }
static class ParticipantIdentityFlow {
    $(Get-T3Members Identity 'IdentityWireBits MsgHello HelloRequesterBoundBlankAck ProtocolRevision TickParticipantHello' ParticipantIdentityFlow)
    internal sealed class IdentityTailState { internal bool contentHelloHeld; }
    static uint LocalContentFingerprint(EtgMultiplayerPlugin.ParticipantIdentityPort port) { return port.Fingerprint(); }
    static void NoteContentDeferral(EtgMultiplayerPlugin.ParticipantIdentityPort port,string side) {}
    internal static void HandleParticipantHello(EtgMultiplayerPlugin.ParticipantIdentityPort port, byte[] packet, PeerHandle endpoint) {
        $throughManifest
    }
}
enum SendResult { Sent }
struct TransportSendPolicy {}
static class SendCoalesceFlow {
    internal interface IPort {
        void StampOfferIfNeeded(byte[] packet);
        SendResult Send(PeerHandle peer,TransportSendPolicy policy,byte[] data,int offset,int count);
    }
    static SendResult? RejectSendTo(IPort port,byte[] packet,PeerHandle peer,out TransportSendPolicy policy) {
        policy=new TransportSendPolicy();return null;
    }
    static SendResult CompleteSendTo(IPort port,byte[] packet,PeerHandle peer,TransportSendPolicy policy,SendResult result){return result;}
    $(Get-T3Members ModSendCoalesce TrySendTo SendCoalesceFlow)
}
public sealed class EtgMultiplayerPlugin : SendCoalesceFlow.IPort {
$members
 $(Get-T3Members Mod 'Magic PacketSize MsgSlotAssign BuildPacket WritePacketHeader')
 $(Get-T3Members Session 'StampSessionOffer HandleSessionHello MsgReject RejectReasonProtocol RejectReasonContentManifest HelloBoundVisualPages BoundSessionLayoutMask')
 $(Get-T3Members SessionAuthorityAccess 'MsgHello HelloRequesterBoundBlankAck HandleParticipantHello wireAdmission')
 $(Get-T3Members ChallengeRoomTransport StampOfferIfNeeded)
 internal struct ParticipantIdentityPort {
    $($portMembers -join "`n")
    internal string RetryTarget { get { return "peer"; } }
    internal uint Fingerprint() { return owner.LocalContentFingerprint(); }
 }
"@ + [Environment]::NewLine + @'
 CompatPickupWireMap pickupWireMap=new CompatPickupWireMap();
 class Cursor {internal bool NonWrapping;} Cursor playerMeshIdCursor=new Cursor();
 Guid associatedMeshOfferAttempt;
 class Ordinals{internal uint activeItemUseOrdinal;} Ordinals activeEffectsState=new Ordinals();
 uint durable; uint DurableActiveItemOrdinal(){return durable;}
 ParticipantIdentityFlow.IdentityTailState identityTailState=new ParticipantIdentityFlow.IdentityTailState();
 bool IsClient=true,TransportReady=true,sendable=true,failFingerprint;
 const float PeerTimeout=10f;
 LinkState link=LinkState.Connected;float sinceLastRx,connectionRetryTimer;int connectionRetryCount;
 bool hosting,contentGateReadyLogged;
 PeerHandle manualPeer=new PeerHandle();byte mySlot=2;
 long contentManifestHeldBack,contentManifestDeferred,contentManifestMatches;
 int attempts,sends;
 Guid participantId=Guid.NewGuid(),connectionProcessId=Guid.NewGuid(),admissionAttemptId=Guid.NewGuid(),wireSessionId;
 uint sessionEpoch,content=0x89abcdef;
 byte[] offer,sent;
 void SendTo(byte[] packet,PeerHandle peer){
    offer=(byte[])packet.Clone();
    SendCoalesceFlow.TrySendTo(this,packet,peer);
 }
 SendResult SendCoalesceFlow.IPort.Send(PeerHandle peer,TransportSendPolicy policy,byte[] data,int offset,int count){
    C(peer==manualPeer && offset==0 && count==data.Length,"wrong destination or outbound range");
    sent=PacketInput.CopyOwned(data,offset,count);sends++;return SendResult.Sent;
 }
 void LogBoth(string message){}
 bool PeerSendable(PeerHandle peer){return sendable;}
 uint LocalContentFingerprint(){attempts++;if(failFingerprint)throw new Exception("fingerprint");return content;}
 static void WriteFloorsWire(byte[] b,int at,uint v){for(int i=0;i<4;i++)b[at+i]=(byte)(v>>(8*i));}
 static int checks;static void C(bool b,string m){if(!b)throw new Exception(m);checks++;}
 void CheckHello(){
  int size=ContentManifest.HelloSize+CompatCatalogHello.TrailerBytes;
  C(sent.Length==size && ContentManifest.IsHelloShape(sent,WireProtocol.Revision),"candidate Hello shape");
  C(CompatCatalogHello.Matches(offer,ContentManifest.HelloSize,pickupWireMap.CatalogStamp,pickupWireMap.LayoutStamp),"unstamped catalog");
  const int offset=13;
  var padded=new byte[offset+size+7];
  sent.CopyTo(padded,offset);
  PacketSlice slice=PacketInput.Slice(padded,offset,size);
  C(slice.ReadUInt32(0)==WireProtocol.Magic && slice[4]==MsgHello && slice[5]==mySlot && slice[6]==WireProtocol.Revision,"Hello header");
  C((slice[7] & (7|HelloRequesterBoundBlankAck|HelloBoundVisualPages))==(7|HelloRequesterBoundBlankAck|HelloBoundVisualPages),"capabilities");
  C(EnvelopeCodec.ReadGuid(padded,offset+8)==participantId && EnvelopeCodec.ReadGuid(padded,offset+24)==connectionProcessId
    && EnvelopeCodec.ReadGuid(padded,offset+ContentManifest.HelloAttemptOffset)==admissionAttemptId,"Hello identities");
  C(slice.ReadUInt32(ContentManifest.HelloFingerprintOffset)==content && slice.ReadInt32(ContentManifest.HelloCompatibilityOffset)==WireProtocol.CompatibilityRevision,"manifest and compatibility");
  C(slice.ReadUInt64(ContentManifest.HelloSize)==pickupWireMap.CatalogStamp
    && slice.ReadUInt64(ContentManifest.HelloSize+8)==(pickupWireMap.LayoutStamp^BoundSessionLayoutMask),"bound catalog trailer");
  var host=new EtgMultiplayerPlugin { hosting=true,IsClient=false,content=this.content };
  host.HandleSessionHello(PacketInput.Exact(padded,offset,size),host.manualPeer);
  C(host.contentManifestMatches==1 && host.sends==0,"matching offer did not reach manifest gate");
  BitConverter.GetBytes(WireProtocol.CompatibilityRevision-1).CopyTo(padded,offset+ContentManifest.HelloCompatibilityOffset);
  host.HandleSessionHello(PacketInput.Exact(padded,offset,size),host.manualPeer);
  C(host.contentManifestMatches==1 && host.sends==1 && host.sent[4]==MsgReject && host.sent[6]==RejectReasonProtocol
    && host.wireAdmission.ProtocolMismatchRejects==1,"previous compatibility not rejected");
 }
 public static int Exercise(){
  var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
  C(a.runId==Guid.Empty&&b.runId==Guid.Empty&&!Object.ReferenceEquals(a.runIdentityHello,b.runIdentityHello),"instance default identity");
  a.sendable=false;a.TickParticipantHello(3);C(a.attempts==0,"not sendable");a.sendable=true;
  a.TickParticipantHello(0);C(a.sends==1,"initial timer zero");a.CheckHello();
  a.TickParticipantHello(.25f);a.sendable=false;a.TickParticipantHello(2);a.sendable=true;
  a.TickParticipantHello(.125f);C(a.attempts==1,"not-sendable tick did not consume countdown");
  a.content=0;a.TickParticipantHello(.125f);C(a.attempts==2&&a.sends==1&&a.contentManifestHeldBack==1,"expiry and hold");
  a.TickParticipantHello(.125f);C(a.attempts==2,"quarter second not due");a.TickParticipantHello(.125f);
  C(a.attempts==3&&a.contentManifestHeldBack==1,"quarter second reached, hold logged once");
  a.content=9;a.TickParticipantHello(.25f);C(a.sends==2&&!a.identityTailState.contentHelloHeld,"release");a.CheckHello();
  a.runIdentityHello.RequestImmediateHello();a.failFingerprint=true;bool failed=false;
  try{a.TickParticipantHello(0);}catch(Exception ex){failed=ex.Message=="fingerprint";}
  C(failed,"attempt threw");a.failFingerprint=false;int before=a.attempts;
  a.TickParticipantHello(.25f);C(a.attempts==before,"0.5 scheduled before fingerprint");
  a.wireSessionId=new Guid("11223344-5566-7788-99aa-bbccddeeff00");a.sessionEpoch=7;
  a.runIdentityHello.BindGameplayRun(a);Guid first=a.runId;C(first==new Guid("00000007-5566-7788-99aa-bbccddeeff00")&&b.runId==Guid.Empty,"wire/epoch + instance isolation");
  a.activeEffectsState.activeItemUseOrdinal=4;a.durable=36;
  C(a.CaptureActiveItemOrdinalReservation()==132&&a.runId==first,"gap 32 reserves without changing identity");
  a.durable=37;C(a.CaptureActiveItemOrdinalReservation()==37&&a.runId==first,"gap 33 preserves durable ordinal and identity");
  a.activeEffectsState.activeItemUseOrdinal=uint.MaxValue-1;
  C(a.CaptureActiveItemOrdinalReservation()==uint.MaxValue&&b.runId==Guid.Empty,"saturation without cross-owner effects");
  a.sessionEpoch=8;a.runIdentityHello.BindGameplayRun(a);C(a.runId!=first&&a.runId==a.GameplayRunId(),"epoch transition");
  b.TickParticipantHello(0);C(b.sends==1,"other timer remained zero");
  a.runIdentityHello.LeaveRun();a.TickParticipantHello(.125f);C(a.runId==Guid.Empty&&a.attempts==before,"leave does not reset timer");
  a.TickParticipantHello(.125f);C(a.attempts==before+1,"timer survived two run binds and leave");
  a.link=LinkState.Connecting;a.sinceLastRx=PeerTimeout;a.sendable=false;before=a.attempts;
  a.TickParticipantHello(0);C(a.attempts==before&&a.connectionRetryCount==1,"retry reset while unsendable");
  a.sendable=true;a.TickParticipantHello(0);C(a.attempts==before+1,"send immediately on connection");
  a.TickParticipantHello(1);C(a.connectionRetryCount==2&&a.connectionRetryTimer==2,"consecutive timeout backs off");
  a.link=LinkState.Connected;a.TickParticipantHello(0);
  C(a.connectionRetryCount==0&&a.connectionRetryTimer==0,"connection clears retry state");
  a.link=LinkState.Connecting;a.TickParticipantHello(0);
  C(a.connectionRetryCount==1&&a.connectionRetryTimer==1,"new outage starts at first retry");
  a.runIdentityHello.BindGameplayRun(a);first=a.runId;a.runIdentityHello.RequestImmediateHello();a.content=0;a.TickParticipantHello(0);
  C(a.runId==first,"immediate retry/deferral do not clear identity");
  return checks;
 }
}
}
'@
Add-Type -CompilerOptions $opt -TypeDefinition $proj
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::Exercise()
Write-Output "PASS W11-02: strict C#5 production Core + TickParticipantHello + GameplayRunId + capture policy/forwarder in memory; $n runtime assertions."
