#requires -Version 7
# #2717: C#5 syntax audit and executable projections of the production owner and replay paths.
$ErrorActionPreference='Stop'
$root=([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$files=@(Get-ChildItem (Join-Path $root src) -Recurse -File -Filter '*.cs')
$libs=@('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object {Join-Path $PSHOME "$_.dll"})
foreach($lib in $libs){Add-Type -Path $lib}
Add-Type -ReferencedAssemblies ($libs+@('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable','System.Text.RegularExpressions')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W805 {
 const string C="WorldReplayOriginContextCore",H="worldReplayOrigin",A="currentEnvelopeBinding";
 static string[] raw={"remoteBlankTable","activeBlankTable","envelopeOrigin"};
 public static string Core,Owner,Alias,Iter,Flip,Queue,Tick,ReceiveOwner;
 public static int Sites,Reads,Ports; public static readonly HashSet<string> Readers=new HashSet<string>();
 static void Need(bool b,string s){if(!b)throw new Exception(s);}
 static string T(SyntaxNode n){return string.Concat(n.DescendantTokens().Select(t=>t.Text));}
 static bool Mut(IdentifierNameSyntax id){
   SyntaxNode n=id;
   var ma=n.Parent as MemberAccessExpressionSyntax;
   if(ma!=null && ma.Name==n)n=ma;
   while(n.Parent is ParenthesizedExpressionSyntax)n=n.Parent;
   var a=n.Parent as AssignmentExpressionSyntax;var arg=n.Parent as ArgumentSyntax;
   return (a!=null && a.Left==n)||(arg!=null && arg.RefOrOutKeyword.RawKind!=0)||n.Parent.IsKind(SyntaxKind.PreIncrementExpression)||n.Parent.IsKind(SyntaxKind.PostIncrementExpression)||n.Parent.IsKind(SyntaxKind.PreDecrementExpression)||n.Parent.IsKind(SyntaxKind.PostDecrementExpression);
 }
 public static void Scan(string src,string file){
   var tree=CSharpSyntaxTree.ParseText(src,new CSharpParseOptions(LanguageVersion.CSharp5));
   var root=tree.GetRoot();Need(!tree.GetDiagnostics().Any(x=>x.Severity==DiagnosticSeverity.Error),"C#5 syntax "+file);
   if(!Regex.IsMatch(src,@"\b(WorldReplayOriginContextCore|worldReplayOrigin|remoteBlankTable|activeBlankTable|envelopeOrigin|currentEnvelopeBinding)\b"))return;
   foreach(var tr in root.DescendantTrivia())if(tr.IsKind(SyntaxKind.DisabledTextTrivia))Need(!Regex.IsMatch(tr.ToString(),@"\b(WorldReplayOriginContextCore|worldReplayOrigin|remoteBlankTable|activeBlankTable|envelopeOrigin|currentEnvelopeBinding)\b"),"unchecked conditional access "+file);
   foreach(var k in root.DescendantTokens()){
     var name=k.ValueText;if(name!=A && name!=H && !raw.Contains(name))continue;
     var n=k.Parent;var c=n.AncestorsAndSelf().OfType<ClassDeclarationSyntax>().FirstOrDefault();
     if(c!=null && c.Identifier.ValueText==C && file=="EtgMultiplayerBlanks.cs")continue;
     if(raw.Contains(name))throw new Exception("outside raw access "+name+"/"+file);
     var prop=n as PropertyDeclarationSyntax;var id=n as IdentifierNameSyntax;
     if(name==A){
        if(prop!=null){
           bool port=(file=="EtgMultiplayerNativeCorpseCapture.cs" && c.Identifier.ValueText=="CorpsePort") ||
             (file=="EtgMultiplayerShrines.cs" && n.Parent is StructDeclarationSyntax &&
               ((StructDeclarationSyntax)n.Parent).Identifier.ValueText=="ShrineTransactionPort");
           if(port){Need(T(prop)=="internaluintcurrentEnvelopeBinding{get{returnowner.currentEnvelopeBinding;}}","invalid binding port "+file);Ports++;continue;}
           Need(Alias==null && T(prop)=="privateuintcurrentEnvelopeBinding{get{returnworldReplayOrigin.EnvelopeBinding;}}","alias "+file);Alias=prop.ToString();
        }
        else {Need(id!=null && !Mut(id),"outside raw write/ref/out "+file);Reads++;Readers.Add(file);}continue;
     }
     if(n is VariableDeclaratorSyntax){Need(Owner==null && T(n.Parent.Parent)=="privatereadonlyWorldReplayOriginContextCoreworldReplayOrigin=newWorldReplayOriginContextCore();","owner field");Owner=n.Parent.Parent.ToString();continue;}
     SyntaxNode target=n; var ma=n.Parent as MemberAccessExpressionSyntax;if(ma!=null && ma.Name==n)target=ma;
     var use=target.Parent as MemberAccessExpressionSyntax;Need(use!=null && use.Expression==target,"owner escape");
     var opname=use.Name.Identifier.ValueText;var fn=n.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
     if(opname=="EnvelopeBinding"){Need(n.Ancestors().OfType<PropertyDeclarationSyntax>().Any(x=>x.Identifier.ValueText==A),"binding getter path");continue;}
     string m=fn==null?"":fn.Identifier.ValueText;
     if(opname=="ReplayTable"){Need(!Mut(use.Name as IdentifierNameSyntax) && (m=="ReplayTableBlankRoutine"||m=="TryApplyTableFlip"||m=="TableBlankPostfix"||m=="TableBlankRoutinePostfix"),"table getter path");continue;}
     var call=use.Parent as InvocationExpressionSyntax;Need(call!=null,"command escape");
     bool allowed=(m=="ReplayTableBlankRoutine"||m=="TryApplyTableFlip")&&(opname=="EnterTableReplay"||opname=="RestoreTableReplay")||
       m=="ClearBlankTransactions" && opname=="ClearTableReplay" || m=="TickRecoveryReceive"&&(opname=="EnterRecoveryEnvelope"||opname=="RestoreRecoveryEnvelope")||m=="DispatchWorldEnvelope"&&opname=="AdmitWorldEnvelope";
     Need(allowed,"unowned command "+m+"/"+opname);Sites++;
   }
   foreach(var c in root.DescendantNodes().OfType<ClassDeclarationSyntax>()){
     if(c.Identifier.ValueText==C){Need(Core==null && c.Modifiers.Any(SyntaxKind.PrivateKeyword) && c.Modifiers.Any(SyntaxKind.SealedKeyword),"core");Core=c.ToString();}
     foreach(var f in c.Members.OfType<FieldDeclarationSyntax>()) if(f.Declaration.Variables.Any(v=>v.Identifier.ValueText=="recoveryReceiveQueue")) {Need(ReceiveOwner==null,"recovery owner");ReceiveOwner=f.ToString();}
   }
   foreach(var m in root.DescendantNodes().OfType<MethodDeclarationSyntax>()){
     switch(m.Identifier.ValueText){
       case "ReplayTableBlankRoutine":Iter=m.ToString();break;case "TryApplyTableFlip":Flip=m.ToString();break;
       case "QueueRecoveryReceive":Queue=m.ToString();break;case "TickRecoveryReceive":Tick=m.ToString();break;
       case "DispatchWorldEnvelope":
          Need(T(m).Contains("if(!AdmitWorldEnvelope(envelope,innerType,outposePayload))return;uintpreviousBinding=currentEnvelopeBinding;worldReplayOrigin.AdmitWorldEnvelope(envelope.OriginBindingId);envelopeDispatchDepth++;try{if(posePayload)"),"admission ordering");
          Need(T(m).Contains("finally{if(--envelopeDispatchDepth!=0)worldReplayOrigin.AdmitWorldEnvelope(previousBinding);}"),"nested origin restore");break;
     }
   }
 }
}
'@
foreach($f in $files){[W805]::Scan([IO.File]::ReadAllText($f.FullName),$f.Name)}
if([W805]::Sites -ne 9 -or [W805]::Ports -ne 2 -or [W805]::Reads -lt 100){throw 'incomplete site inventory'}
$neg=0
foreach($bad in 'p.currentEnvelopeBinding=1;','F(out p.currentEnvelopeBinding);','F(ref p.currentEnvelopeBinding);','p.activeBlankTable=null;','var stolen=p.worldReplayOrigin;'){
 try{[W805]::Scan("class Fake{void Bad(){ $bad }}",'negative.cs')}
 catch{if($_.Exception.ToString() -notmatch 'outside raw|owner escape'){throw};$neg++}
}
if($neg -ne 5){throw 'negative controls accepted'}
$receiveSource=[IO.File]::ReadAllText((Join-Path $root 'src/Session/EtgMultiplayerRecoveryReceive.cs'))
$model='using System.Collections;using EtgMultiplayer;'+$receiveSource+'public class W805Runtime{'+[W805]::Core+[W805]::Owner+[W805]::Alias+[W805]::Iter+[W805]::Flip+[W805]::ReceiveOwner+[W805]::Queue+[W805]::Tick+@'
 class Vector2{} static class DungeonData{public enum Direction{X,Y}}
 class FlippableCover{public bool IsFlipped;public DungeonData.Direction DirectionFlipped; public object specRigidbody=new object();public Action during;
   public void ForceSetFlipper(object p){}public void Flip(DungeonData.Direction d){during();IsFlipped=true;DirectionFlipped=d;}}
 class GameManager{public static GameManager Instance=new GameManager();public object PrimaryPlayer=new object();}
 class Scope{public bool replayingTableFlip; public Scope replayQueue {get{return this;}} public void BeginTableReplay(){replayingTableFlip=true;}public void EndTableReplay(bool b){replayingTableFlip=b;}}
 Scope environmentState=new Scope(); bool remote=true;bool IsRemoteBlankTable(FlippableCover t){return remote;}
 void MoveTableToWorldPosition(FlippableCover t,Vector2 p){}void ReindexTableAfterMove(FlippableCover t){}void EnvironmentLogThrottled(string k,string msg){}
 class Peer{public uint originBinding;}Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
 bool sessionStarted=true,IsClient;Guid wireSessionId;uint sessionEpoch;int myFloor,hostFloorCounter;PeerHandle manualPeer;

 const byte MsgNpcTradeRequest=1,MsgNpcTradeReply=2;static class CrestOfferingWire{public const byte Message=3;}static class NpcOxSourceWire{public const byte Message=4;}
 Action handled;void ProcessReceivedNpcTradeRequest(byte[] p,PeerHandle s){handled();}void ProcessReceivedNpcTradeReply(byte[] p){handled();}void ProcessReceivedCrestOffering(byte[] p,PeerHandle s){handled();}void ProcessReceivedNpcOxSource(byte[] p){handled();}
 static int checks;static void Ok(bool b){if(!b)throw new Exception("runtime check "+checks);checks++;}
 class Steps:IEnumerator,IDisposable{public Action step,end;int n;public bool MoveNext(){step();return ++n==1;}public object Current{get{return 17;}}public void Reset(){}public void Dispose(){end();}}
 public static int Verify(){var p=new W805Runtime();var q=new W805Runtime();var c=p.worldReplayOrigin;
   Ok(c.ReplayTable==null && p.currentEnvelopeBinding==0 && !ReferenceEquals(c,q.worldReplayOrigin));
   var outer=new FlippableCover();var inner=new FlippableCover();c.EnterTableReplay(outer);c.AdmitWorldEnvelope(39);
   inner.during=delegate{Ok(c.ReplayTable==inner && p.environmentState.replayingTableFlip && p.currentEnvelopeBinding==39);};
   Ok(p.TryApplyTableFlip(inner,null,1) && c.ReplayTable==outer && !p.environmentState.replayingTableFlip);
   inner.IsFlipped=false;p.remote=false;bool sawLocal=false;inner.during=delegate{sawLocal=c.ReplayTable==null;throw new InvalidOperationException();};
   Ok(!p.TryApplyTableFlip(inner,null,1) && sawLocal && c.ReplayTable==outer);
   var steps=new Steps();int calls=0;bool disposed=false;steps.step=delegate{Ok(c.ReplayTable==inner);calls++;};steps.end=delegate{disposed=true;Ok(c.ReplayTable==outer);};
   var it=p.ReplayTableBlankRoutine(steps,inner);Ok(it.MoveNext() && (int)it.Current==17 && c.ReplayTable==outer);
   Ok(!it.MoveNext() && calls==2 && disposed && c.ReplayTable==outer);
   disposed=false;steps.step=delegate{Ok(c.ReplayTable==inner);throw new InvalidOperationException();};it=p.ReplayTableBlankRoutine(steps,inner);
   try{it.MoveNext();throw new Exception("no exception");}catch(InvalidOperationException){}Ok(c.ReplayTable==outer && disposed);
   var h=new PeerHandle();p.peers[h]=new Peer{originBinding=39};var pkt=new byte[]{0,0,0,0,1};
   p.QueueRecoveryReceive(pkt,h);c.AdmitWorldEnvelope(75);int callbacks=0;p.handled=delegate{Ok(p.currentEnvelopeBinding==39 && c.ReplayTable==outer);callbacks++;};p.TickRecoveryReceive();Ok(callbacks==1 && p.currentEnvelopeBinding==75);
   c.AdmitWorldEnvelope(39);p.QueueRecoveryReceive(pkt,h);c.AdmitWorldEnvelope(96);p.handled=delegate{Ok(p.currentEnvelopeBinding==39);throw new InvalidOperationException();};
   try{p.TickRecoveryReceive();throw new Exception("no exception");}catch(InvalidOperationException){}Ok(p.currentEnvelopeBinding==96 && c.ReplayTable==outer);
   c.ClearTableReplay();Ok(c.ReplayTable==null && p.currentEnvelopeBinding==96 && q.currentEnvelopeBinding==0 && q.worldReplayOrigin.ReplayTable==null);
   var flags=(System.Reflection.BindingFlags)62;var fields=c.GetType().GetFields(flags);Ok(fields.Length==2);foreach(var f in fields)Ok(f.IsPrivate && !f.IsStatic && (f.FieldType==typeof(uint)||f.FieldType==typeof(FlippableCover)));
   foreach(var m in c.GetType().GetMethods(flags)){Ok(!m.IsStatic && (m.ReturnType==typeof(void)||m.ReturnType==typeof(uint)||m.ReturnType==typeof(FlippableCover)));foreach(var arg in m.GetParameters())Ok(!arg.ParameterType.IsByRef && (arg.ParameterType==typeof(uint)||arg.ParameterType==typeof(FlippableCover)));}
   return checks;
 }
}
namespace EtgMultiplayer { internal struct PeerHandle{} internal static class WireProtocol{public const int ScopeFloor=2;public static int ScopeOf(int b){return 0;}} }
'@
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0414'
$n=[W805Runtime]::Verify()
"PASS W8-05: $($files.Count) sources; raw writes/ref/out outside core=0; $([W805]::Sites) mutation calls; $([W805]::Reads) binding reads in $([W805]::Readers.Count) files; $neg negatives; $n C#5 runtime checks."
