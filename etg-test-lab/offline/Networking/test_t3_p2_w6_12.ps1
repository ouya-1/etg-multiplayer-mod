#requires -Version 7.0
# #2701: core and actual caller projections, C#5, entirely in memory.
$ErrorActionPreference='Stop'
$src=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$libs=@('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp')|ForEach-Object {Join-Path $PSHOME "$_.dll"}
foreach($lib in $libs){Add-Type -Path $lib}
Add-Type -ReferencedAssemblies ($libs+@('System.Runtime','System.Collections','System.Linq','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W612 {
 const string Core="CoinBaselineSnapshotStateCore", Holder="coinBaselineSnapshots";
 static readonly string[] raw={"coinBaselineSequence","pendingCoinSnapshot"};
 static readonly string[] queries={"AtSequenceLimit","PreparedSequence","HasPending","HasPayload"};
 static readonly string[] commands={"CommitNextSequence","ResetSequence","RetryDue","ExpireStale","IsCurrentSequence","Begin","MarkNewChunk","DeferPendingRetry","CompletePending","ReleasePending","ApplyPending"};
 public static int[] writes=new int[2]; public static int holders, owners, rawRefs, innerWrites;
 public static string Tok(SyntaxNode n){return String.Concat(n.DescendantTokens().Select(t=>t.Text));}
 public static void Need(bool b,string why){if(!b)throw new Exception(why);}
 public static CompilationUnitSyntax Parse(string s){var t=CSharpSyntaxTree.ParseText(s,new CSharpParseOptions(LanguageVersion.CSharp5));var d=t.GetDiagnostics().FirstOrDefault(a=>a.Severity==DiagnosticSeverity.Error);Need(d==null,d==null?"":d.ToString());return (CompilationUnitSyntax)t.GetRoot();}
 static void Bad(string what){throw new Exception("ownership: "+what);}
 static bool Mutates(SyntaxNode x){while(x.Parent is ParenthesizedExpressionSyntax)x=x.Parent; var a=x.Parent as AssignmentExpressionSyntax;return (a!=null&&a.Left==x)||x.Parent.IsKind(SyntaxKind.PostIncrementExpression)||x.Parent.IsKind(SyntaxKind.PreIncrementExpression)||x.Parent.IsKind(SyntaxKind.PostDecrementExpression)||x.Parent.IsKind(SyntaxKind.PreDecrementExpression);}
 public static void Audit(CompilationUnitSyntax r,bool intended,bool holderFile){
 foreach(var t in r.DescendantTrivia().Where(a=>a.IsKind(SyntaxKind.DisabledTextTrivia)))
  if(SyntaxFactory.ParseTokens(t.ToString()).Any(k=>raw.Contains(k.ValueText)||k.ValueText==Holder||k.ValueText==Core)) Bad("disabled target usage requires review");
 var c=r.DescendantNodes().OfType<ClassDeclarationSyntax>().SingleOrDefault(t=>t.Identifier.ValueText==Core);
 if((c!=null)!=intended)Bad("wrong core file");
 if(c!=null){
  owners++; var ns=c.Parent as NamespaceDeclarationSyntax;
  Need(c.Modifiers.ToString()=="internal sealed"&&ns!=null&&ns.Name.ToString()=="EtgMultiplayer"&&r.Members.Count==1&&r.Members[0]==ns&&ns.Members.Count==1,"standalone namespace-level internal sealed core");
  var fields=c.Members.OfType<FieldDeclarationSyntax>().Select(Tok).ToArray();
  Need(fields.SequenceEqual(new[]{"privateulongcoinBaselineSequence;","privatePendingCoinSnapshotpendingCoinSnapshot;"}),"two private fields, implicit defaults");
  var props=c.Members.OfType<PropertyDeclarationSyntax>().ToArray();
  Need(new HashSet<string>(props.Select(p=>p.Identifier.ValueText)).SetEquals(queries)&&props.All(p=>(p.Type.ToString()=="bool"||p.Type.ToString()=="ulong")&&p.AccessorList.Accessors.Count==1&&p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)),"scalar queries");
  var ms=c.Members.OfType<MethodDeclarationSyntax>().ToArray();
  Need(new HashSet<string>(ms.Select(m=>m.Identifier.ValueText)).SetEquals(commands.Concat(new[]{"IsCurrent"}))&&ms.All(m=>new[]{"bool","ulong","void"}.Contains(m.ReturnType.ToString())&&!m.Modifiers.Any(SyntaxKind.StaticKeyword)&&m.ParameterList.Parameters.All(p=>p.Modifiers.Count==0)),"no collection or alias API");
  var nested=c.Members.OfType<ClassDeclarationSyntax>().Single();Need(nested.Identifier.ValueText=="PendingCoinSnapshot" && nested.Modifiers.ToString()=="private sealed"&&c.Members.Count==2+props.Length+ms.Length+1,"no other core surface");
 }
 foreach(var n in r.DescendantNodes()){
  var f=n as FieldDeclarationSyntax;
  if(f!=null){foreach(var v in f.Declaration.Variables){
   var name=v.Identifier.ValueText;
   if(raw.Contains(name)&&(c==null||f.Parent!=c))Bad("field mirror "+name);
   if(name==Holder){var owner=f.Parent as ClassDeclarationSyntax;var ns=owner==null?null:owner.Parent as NamespaceDeclarationSyntax;
    if(!holderFile||owner==null||owner.Identifier.ValueText!="EtgMultiplayerPlugin"||owner.Modifiers.ToString()!="public partial"||ns==null||ns.Name.ToString()!="EtgMultiplayer"||Tok(f)!="privatereadonlyCoinBaselineSnapshotStateCorecoinBaselineSnapshots=newCoinBaselineSnapshotStateCore();")Bad("holder");holders++;}}}
  var p=n as PropertyDeclarationSyntax;if(p!=null&&raw.Contains(p.Identifier.ValueText))Bad("raw property");
  var id=n as IdentifierNameSyntax;if(id==null)continue;var nameId=id.Identifier.ValueText;
  if(nameId!=Holder&&!raw.Contains(nameId))continue;
  SyntaxNode x=id;var q=x.Parent as MemberAccessExpressionSyntax;if(q!=null&&q.Name==x)x=q;
  if(nameId==Holder){var mem=x.Parent as MemberAccessExpressionSyntax;
   if(mem==null||mem.Expression!=x)Bad("holder escape");
   var a=mem.Parent as ArgumentSyntax;var inv=mem.Parent as InvocationExpressionSyntax;
   if(queries.Contains(mem.Name.Identifier.ValueText)){if(Mutates(mem)||(a!=null&&a.RefKindKeyword.RawKind!=0))Bad("query write");}
   else if(!commands.Contains(mem.Name.Identifier.ValueText)||inv==null||inv.Expression!=mem)Bad("unknown/escaping command");
   continue;
  }
  if(c==null||id.Ancestors().OfType<TypeDeclarationSyntax>().First()!=c)Bad("outside raw "+nameId);
  rawRefs++;
  if(x.Ancestors().OfType<ArgumentSyntax>().Any(a=>a.RefKindKeyword.RawKind!=0))Bad("raw ref/out");
  if(Mutates(x))writes[Array.IndexOf(raw,nameId)]++;
  else {SyntaxNode y=x;while((y.Parent is MemberAccessExpressionSyntax&&((MemberAccessExpressionSyntax)y.Parent).Expression==y)||(y.Parent is ElementAccessExpressionSyntax&&((ElementAccessExpressionSyntax)y.Parent).Expression==y))y=y.Parent;if(y!=x&&Mutates(y))innerWrites++;}
 }
 }
 public static TypeDeclarationSyntax Plugin(SyntaxNode r){return r.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="EtgMultiplayerPlugin");}
 public static TypeDeclarationSyntax Pump(CompilationUnitSyntax r){
  var ns=r.Members.OfType<NamespaceDeclarationSyntax>().Single();
  var p=ns.Members.OfType<ClassDeclarationSyntax>().Single();
  Need(ns.Name.ToString()=="EtgMultiplayer"&&ns.Members.Count==1&&p.Identifier.ValueText=="CoinBaselineTransferPump"&&p.Modifiers.ToString()=="internal static","standalone transfer pump");
  return p;
 }
 public static TypeDeclarationSyntax Port(TypeDeclarationSyntax p){return p.Members.OfType<StructDeclarationSyntax>().Single(t=>t.Identifier.ValueText=="CoinBaselinePort");}
 public static MethodDeclarationSyntax M(TypeDeclarationSyntax p,string name){return p.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText==name);}
 public static int Fields(TypeDeclarationSyntax p){return p.Members.OfType<FieldDeclarationSyntax>().Where(f=>!f.Modifiers.Any(SyntaxKind.StaticKeyword)&&!f.Modifiers.Any(SyntaxKind.ConstKeyword)).Sum(f=>f.Declaration.Variables.Count);}
 public static int PluginFields(SyntaxNode r){return r.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(c=>c.Identifier.ValueText=="EtgMultiplayerPlugin").Sum(c=>Fields(c));}
 public static string Project(TypeDeclarationSyntax p,string[] names){return String.Join("\n",names.Select(n=>M(p,n).ToString()));}
 public static MemberDeclarationSyntax Member(TypeDeclarationSyntax p,string name){
  return p.Members.Single(m=>{
   var field=m as FieldDeclarationSyntax; if(field!=null)return field.Declaration.Variables.Any(v=>v.Identifier.ValueText==name);
   var method=m as MethodDeclarationSyntax; if(method!=null)return method.Identifier.ValueText==name;
   var prop=m as PropertyDeclarationSyntax; if(prop!=null)return prop.Identifier.ValueText==name;
   var type=m as TypeDeclarationSyntax; if(type!=null)return type.Identifier.ValueText==name;
   var ctor=m as ConstructorDeclarationSyntax; return ctor!=null&&ctor.Identifier.ValueText==name;
  });
 }
 // Keep the real rollover method, its complete port path and the source type headers;
 // grant/ACK methods on the same interface are unrelated to the snapshot contract.
 static readonly string[] rollover={"RolloverReady","WithinLimits","Prepare","Build","PreparedSequence","Floor","Install","CommitSequence","Reconcile","ClearDeliveries","Register"};
 static string Shape(TypeDeclarationSyntax t,IEnumerable<string> members){
  return t.ToString().Substring(0,t.OpenBraceToken.SpanStart-t.SpanStart+1)+"\n"+String.Join("\n",members)+"\n}";
 }
 public static string RolloverCore(TypeDeclarationSyntax c){
  var api=(InterfaceDeclarationSyntax)Member(c,"IPort");
  return Shape(c,new[]{Member(c,"coinNamespace").ToString(),Member(c,"Active").ToString(),
   M(c,"CommitPreparedHostRollover").ToString(),Shape(api,rollover.Select(n=>Member(api,n).ToString())),M(c,"TryRollover").ToString()});
 }
 public static string RolloverPort(TypeDeclarationSyntax p){
  return Shape(p,new[]{"owner","source","CoinNamespacePort"}.Concat(rollover).Select(n=>Member(p,n).ToString()));
 }
 public static void VerifyHost(TypeDeclarationSyntax c,TypeDeclarationSyntax owner,TypeDeclarationSyntax port){
  Need(Tok(M(owner,"TryRolloverHostCoins").Body)=="{returncoinNamespaceInstall.TryRollover(newCoinNamespacePort(this,null));}"&&
   Tok(port.BaseList)==":CoinNamespaceInstallCore.IPort","rollover route");
  var ss=M(c,"TryRollover").Body.Statements;
  Need(Tok(ss[0])=="if(!port.RolloverReady||Active==ulong.MaxValue||!port.WithinLimits)returnfalse;"&&
   Tok(Member(port,"WithinLimits"))=="publicboolWithinLimits{get{return!owner.coinBaselineSnapshots.AtSequenceLimit&&owner.currencyState.worldCoins.Count<=1024;}}","rollover cap");
  int i=Array.FindIndex(ss.Select(Tok).ToArray(),s=>s=="byte[]payload=port.Build(replacement,Active+1);");
  Need(i>0&&Tok(ss[i+1])=="if(!CoinBaselineWire.ValidPayload(payload))returnfalse;"&&
   Tok(ss[i+2]).Contains("newCoinBaselineWire.Snapshot(payload,port.PreparedSequence,port.Floor,revision-1)")&&
   Tok(ss[i+3])=="port.Install(replacement);"&&Tok(ss[i+4])=="CommitPreparedHostRollover();"&&Tok(ss[i+5])=="port.CommitSequence();","host order");
  Need(Tok(M(port,"Build").Body)=="{returnowner.BuildCoinBaseline(replacement,generation);}"&&
   Tok(Member(port,"PreparedSequence"))=="publiculongPreparedSequence{get{returnowner.coinBaselineSnapshots.PreparedSequence;}}"&&
   Tok(Member(port,"Floor"))=="publicintFloor{get{returnowner.hostFloorCounter;}}"&&
   Tok(M(port,"Install").Body)=="{owner.currencyState.coinTerminals.InstallPreparedBaseline(replacement);}"&&
   Tok(M(port,"CommitSequence").Body)=="{owner.coinBaselineSnapshots.CommitNextSequence();}","host port bindings");
 }
 public static string Clear(TypeDeclarationSyntax p){
  var i=M(p,"ClearWorldCoins").Body.Statements.OfType<IfStatementSyntax>().Single(s=>s.Condition.ToString()=="hosting"&&s.Else!=null);
  Need(Tok(i.Else.Statement)=="{WorldCoinReset();coinBaselineSnapshots.ReleasePending();currencyState.coinIncomeProgress.ResetBaselineRequest();}","client cleanup");
  return i.Else.Statement.ToString();
 }
 public static void VerifyTransfer(TypeDeclarationSyntax p, TypeDeclarationSyntax pump){
  var port=Port(p);
  string cut=Tok(M(pump,"TryAdvanceHostCoinCut"));
  Need(Tok(M(p,"TryAdvanceHostCoinCut").Body)=="{returnCoinBaselineTransferPump.TryAdvanceHostCoinCut(newCoinBaselinePort(this),currencyState);}"&&
   cut.Contains("||port.AtSequenceLimit||currencyState.worldCoins.Count>1024)returnfalse;")&&
   Tok(port.Members.OfType<PropertyDeclarationSyntax>().Single(pr=>pr.Identifier.ValueText=="AtSequenceLimit")).Contains("returnowner.coinBaselineSnapshots.AtSequenceLimit;")&&
   Tok(port.Members.OfType<PropertyDeclarationSyntax>().Single(pr=>pr.Identifier.ValueText=="PreparedSequence")).Contains("returnowner.coinBaselineSnapshots.PreparedSequence;")&&
   Tok(M(port,"CommitSequence").Body)=="{returnowner.coinBaselineSnapshots.CommitNextSequence();}"&&
   Tok(M(port,"ClearDeliveries").Body)=="{owner.coinBaselineDeliveries.Clear();}"&&
   cut.Contains("if(!CoinBaselineWire.ValidPayload(payload))returnfalse;CoinBaselineTransferWrite(payload,38,frontier);CoinBaselineWire.Snapshotsnapshot=newCoinBaselineWire.Snapshot(payload,port.PreparedSequence,port.HostFloor,frontier);port.CommitSequence();port.ClearDeliveries();"),"cut guard and reserve/commit order");
  Need(Tok(M(p,"ResetCoinBaselineTransfers").Body)=="{coinBaselineDeliveries.Clear();coinBaselineReceiver=newCoinBaselineWire.Receiver();coinBaselineSnapshots.ResetSequence();coinSnapshotApplying=false;coinSnapshotRevisionBoundary=0;}","reset order or destructive pending reset");
  string h=Tok(M(pump,"HandleCoinBaselineChunk"));
  Need(Tok(M(p,"HandleCoinBaselineChunk").Body)=="{CoinBaselineTransferPump.HandleCoinBaselineChunk(newCoinBaselinePort(this),currencyState,packet);}"&&
   h.Contains("port.BeginOrKeep(BitConverter.ToUInt64(packet,8));")&&
   h.Contains("if(port.MarkNewChunk(packet))port.DeferRetry(UnityEngine.Time.unscaledTime+Port.RequestSeconds);")&&
   h.Contains("port.Complete(payload);}elseport.Release();currencyState.InvalidatePair();")&&
   Tok(M(port,"BeginOrKeep").Body)=="{owner.BeginOrKeepCoinBaselineSnapshot(sequence);}"&&
   Tok(M(port,"MarkNewChunk").Body)=="{returnowner.coinBaselineSnapshots.MarkNewChunk(packet);}"&&
   Tok(M(port,"DeferRetry").Body)=="{owner.coinBaselineSnapshots.DeferPendingRetry(nextRetry);owner.currencyState.coinIncomeProgress.DeferBaselineRequest(nextRetry);}"&&
   Tok(M(port,"Complete").Body)=="{owner.coinBaselineSnapshots.CompletePending(payload);}"&&
   Tok(M(port,"Release").Body)=="{owner.coinBaselineSnapshots.ReleasePending();}","chunk contract");
  Need(Tok(M(p,"MatchesCoinBaselineSnapshot").Body)=="{returnreceiver==coinBaselineReceiver&&wire==wireSessionId&&epoch==sessionEpoch&&binding==localOriginBinding&&floor==myFloor&&branch==IncomeBranch();}","receiver, wire, epoch, binding, floor, then lazy branch");
  Need(Tok(M(p,"BeginOrKeepCoinBaselineSnapshot").Body)=="{if(!coinBaselineSnapshots.IsCurrentSequence(this,sequence))coinBaselineSnapshots.Begin(coinBaselineReceiver,wireSessionId,sessionEpoch,myFloor,localOriginBinding,IncomeBranch(),sequence);}","capture only for a new scope or sequence");
  Need(Tok(M(p,"ApplyPendingCoinSnapshot").Body)=="{coinSnapshotApplying=true;coinSnapshotRevisionBoundary=coinBaselineReceiver.Frontier;try{HandleCoinBaseline(payload);}finally{coinSnapshotApplying=false;}}","apply finally");
 }
}
'@
$files=@(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
$parts=@{};$economy='Gameplay/ItemsAndOther/Economy/'
foreach($f in $files){
 if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "linked source $f"}
 $r=[IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')
 $s=[IO.File]::ReadAllText($f.FullName)
 $coreFile=$r -ceq ($economy+'EtgMultiplayerCoinBaselineSnapshotStateCore.cs')
 $transferFile=$r -ceq ($economy+'EtgMultiplayerCoinBaselineTransfer.cs')
 $holderFile=$r -ceq 'World/EtgMultiplayerNpcCoopFixes.cs'
 try{$tree=[W612]::Parse($s);[W612]::Audit($tree,$coreFile,$holderFile)}catch{throw "$r : $_"}
 if($coreFile){$corePluginFields=[W612]::PluginFields($tree);$parts[$f.Name]=$tree.Members[0].Members[0]}
 elseif($transferFile){$transferTree=$tree; $pump=[W612]::Pump($tree)}
 elseif($r -ceq ($economy+'EtgMultiplayerCoinNamespace.cs')){
  $ns=$tree.Members[0];$n=$ns.Members[0];$nsPluginFields=[W612]::PluginFields($tree)
  if($tree.Members.Count -ne 1 -or $ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1 -or
     $n.Identifier.ValueText -cne 'CoinNamespaceInstallCore' -or $n.Modifiers.ToString() -cne 'internal sealed'){throw 'expected standalone CoinNamespaceInstallCore'}
 }
 elseif($r -ceq 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerPersonalLootDedup.cs'){$nsOwner=[W612]::Plugin($tree)}
 elseif($holderFile -or $r -ceq ($economy+'EtgMultiplayerCurrency.cs')){$parts[$f.Name]=[W612]::Plugin($tree)}
}
if([W612]::owners -ne 1 -or [W612]::holders -ne 1 -or ([W612]::writes -join '/') -ne '2/2' -or [W612]::innerWrites -ne 4){throw 'wrong owner/write counts'}
$bad=@('coinBaselineSequence=9;','++p.coinBaselineSequence;','F(ref p.coinBaselineSequence);','F(out pendingCoinSnapshot);','x.pendingCoinSnapshot.seenChunks[0]=false;','F(coinBaselineSnapshots);','coinBaselineSnapshots.PreparedSequence++;','F(coinBaselineSnapshots.ReleasePending);','p.\u0070endingCoinSnapshot=null;')
foreach($m in $bad){try{[W612]::Audit([W612]::Parse("class Bad{void M(){$m}}"),$false,$false)}catch{if($_.Exception.GetBaseException().Message.StartsWith('ownership:')){continue};throw};throw "undetected: $m"}
$t=$parts['EtgMultiplayerNpcCoopFixes.cs'];$u=$parts['EtgMultiplayerCurrency.cs'];$c=$parts['EtgMultiplayerCoinBaselineSnapshotStateCore.cs']
$nsPort=[W612]::Member($nsOwner,'CoinNamespacePort')
[W612]::VerifyHost($n,$nsOwner,$nsPort)
$nsCore=[W612]::RolloverCore($n);$nsPortSource=[W612]::RolloverPort($nsPort)
$nsHolder=[W612]::Member($nsOwner,'coinNamespaceInstall');$nsRoute=[W612]::M($nsOwner,'TryRolloverHostCoins')
[W612]::VerifyTransfer($t,$pump)
$stateNames='coinBaselineSnapshots','coinBaselineDeliveries','coinBaselineReceiver','coinSnapshotApplying','coinSnapshotRevisionBoundary'
$holder=($t.Members | Where-Object {$_.Declaration.Variables.Identifier.ValueText | Where-Object {$_ -cin $stateNames}} | ForEach-Object ToString) -join [char]10
if (($holder -split ';').Count -ne 6) { throw 'Expected five projected transfer fields' }
$port=[W612]::Port($t)
$pumpImports=($transferTree.Usings | ForEach-Object ToString) -join [char]10
$pumpUnit=$transferTree.Members[0].ToString()
$coinConsts=($u.Members | Where-Object {$_.Declaration.Variables.Identifier.ValueText | Where-Object {$_ -cin 'CoinPhaseGrounded','CoinPhaseExpired','CoinBaselineRequestSeconds'}} | ForEach-Object ToString) -join [char]10
$queue=[W612]::Project($t,[string[]]@('MatchesCoinBaselineSnapshot','BeginOrKeepCoinBaselineSnapshot','QueueCoinBaseline','TickCoinBaselineRecovery','ApplyPendingCoinSnapshot','ResetCoinBaselineTransfers'))
$clean=[W612]::Clear($u)
$delivery=($t.Members|Where-Object {$_.Kind() -eq 'ClassDeclaration' -and $_.Identifier.ValueText -ceq 'CoinBaselineDelivery'}).ToString()
$fixture=@"
using System.Reflection;
$pumpImports
$pumpUnit
namespace UnityEngine { static class Time { internal static float unscaledTime; } }
namespace EtgMultiplayer {
enum SendResult { Sent, BufferConsumed }
static class CoinTerminalState { internal const byte Grounded=1, Collected=3, Expired=4; }
static class CoinBaselineWire{
 internal const int Chunk=1024;internal static bool ValidPayload(byte[] b){return b!=null&&b.Length>0;}
 internal enum Result { Ignored, Pending, Complete, Rejected }
 internal static bool Validate(byte[] packet){throw new InvalidOperationException("unexpected packet validation");}
 internal class Receiver{internal uint Frontier=19;
  internal Result Accept(byte[] packet,Guid wire,uint epoch,int floor,out byte[] payload){throw new InvalidOperationException("unexpected packet receive");}}
 internal class Snapshot{
  internal int floor;internal ulong id;internal int Count { get { return 1; } }
  internal Snapshot(byte[] data,ulong sequence,int f,uint rev){if(data[0]==255)throw new ApplicationException("snapshot");floor=f;id=sequence;}
  internal byte[] Packet(int cursor){throw new InvalidOperationException("unexpected wire packet");}
 }
}
class CoinTerminalLedger{internal class Record{internal uint CoinId,Revision;internal byte State;}internal uint CutRevision=4;
 internal bool AtCapacity { get { return false; } }
 internal Dictionary<uint,Record> SnapshotRecords(){return new Dictionary<uint,Record>();}
 internal void CompactBehindCut(uint revision){throw new InvalidOperationException("empty ledger cannot compact");}
 internal bool RevisionExhausted;
 internal static CoinTerminalLedger CreateNamespace(){return new CoinTerminalLedger();}
 internal bool MarkGrounded(uint id,uint revision){throw new InvalidOperationException("unexpected grounded coin");}
 internal uint RevisionOf(uint id){throw new InvalidOperationException("unexpected coin revision lookup");}
 internal Action AtInstall;internal void InstallPreparedBaseline(CoinTerminalLedger p){AtInstall();}}
class Progress{internal float CoinBaselineRequestAt;internal Action OnReset;internal void ResetBaselineRequest(){OnReset();}
 internal void DeferBaselineRequest(float now){CoinBaselineRequestAt=now;}}
class EtgMultiplayerCurrencyState{
 internal List<uint> pendingCoinExpirations=new List<uint>();
 internal CoinTerminalLedger coinTerminals=new CoinTerminalLedger();
 internal Progress coinIncomeProgress=new Progress();internal bool incomeBaselineInstalled;
 internal Dictionary<uint,EtgMultiplayerPlugin.WorldCoin> worldCoins=new Dictionary<uint,EtgMultiplayerPlugin.WorldCoin>();
 internal List<EtgMultiplayerPlugin.CoinFlight> coinFlights=new List<EtgMultiplayerPlugin.CoinFlight>();
 internal List<int> coinRemoveResends=new List<int>(),coinClaims=new List<int>();
 internal Dictionary<int,EtgMultiplayerPlugin.AnnounceWindow> announceWindows=new Dictionary<int,EtgMultiplayerPlugin.AnnounceWindow>();
 internal List<uint> announcePruneScratch=new List<uint>();
 internal void InvalidatePair(){incomeBaselineInstalled=false;}
}
$c
$nsCore
public partial class EtgMultiplayerPlugin{
$coinConsts
$holder
$delivery
$port
$queue
$nsHolder
$nsRoute
$nsPortSource
void ClientClear()$clean
internal class Handle{internal bool IsValid=true;}
internal class Peer{internal int assignedSlot=1;internal Guid incarnationId=Guid.NewGuid();internal Handle handle=new Handle();}
internal class WorldCoin {
 internal uint coinId,revision;internal byte phase;internal int floor;internal Pose position;
 internal struct Pose{internal float x,y;}
}
internal class CoinFlight{internal WorldCoin coin;}
internal struct AnnounceReceipt{internal uint CoinId,Revision;}
internal class AnnounceWindow{internal Dictionary<uint,AnnounceReceipt> Active=new Dictionary<uint,AnnounceReceipt>();}
void RetireCoinView(WorldCoin coin){throw new InvalidOperationException("unexpected coin retirement");}
class Readiness{internal bool GameplayAllowed;internal void CancelInstall(string reason){throw new InvalidOperationException("unexpected readiness change");}}
readonly Readiness recoveryReadiness=new Readiness();
readonly EtgMultiplayerCurrencyState currencyState=new EtgMultiplayerCurrencyState();
Guid wireSessionId=Guid.NewGuid(),branch=Guid.NewGuid();uint sessionEpoch=1,localOriginBinding=1;int myFloor=1,mySlot=1,hostFloorCounter=1;
bool IsClient=true,sessionStarted=true,hosting=true,ready;byte[] bytes={5};int builds,requests;string reason;Action<byte[]> onApply;Action onWorld;
int branchReads; Guid IncomeBranch(){branchReads++;return branch;}void WorldCoinReset(){onWorld();}
int nextRolloverSeat;
Peer FindPeerBySlot(int slot){
 if(nextRolloverSeat==0)throw new InvalidOperationException("empty ledger cannot publish a cut");
 C(slot==nextRolloverSeat++&&coinNamespaceInstall.Active==2&&Seq()==1,"seat lookup after commits"); return null;
}
byte[] WrapRunPacket(byte[] packet){throw new InvalidOperationException("unexpected wire wrapping");}
SendResult TrySendTo(byte[] packet,Handle handle){throw new InvalidOperationException("unexpected transport send");}
byte[] BuildCoinBaseline(params object[] args){builds++;return bytes;}bool IncomeApplicationReady(bool v){return ready;}
void RequestIncomeBaseline(string why){requests++;reason=why;}void HandleCoinBaseline(byte[] b){onApply(b);}
public static long ReuseBytes;static int checks;static void C(bool v,string why){if(!v)throw new Exception(why);checks++;}
static FieldInfo SeqField(){return typeof(CoinBaselineSnapshotStateCore).GetField("coinBaselineSequence",BindingFlags.NonPublic|BindingFlags.Instance);}
ulong Seq(){return (ulong)SeqField().GetValue(coinBaselineSnapshots);}
static byte[] Packet(int at){var p=new byte[24];Buffer.BlockCopy(BitConverter.GetBytes(2048),0,p,16,4);Buffer.BlockCopy(BitConverter.GetBytes(at),0,p,20,4);return p;}
public static int Run(){checks=0;new EtgMultiplayerPlugin().Exercise();return checks;}
void Exercise(){
 var a=coinBaselineSnapshots;var peer=new Peer();var b=new EtgMultiplayerPlugin();
 C(Seq()==0&&!a.HasPending&&!a.AtSequenceLimit&&a.PreparedSequence==1&&b.Seq()==0&&!b.coinBaselineSnapshots.HasPending&&!ReferenceEquals(a,b.coinBaselineSnapshots),"independent defaults");
 a.ExpireStale(this);C(branchReads==0,"empty inbox never resolves branch");
 BeginOrKeepCoinBaselineSnapshot(40);C(branchReads==1,"first window captures branch once");BeginOrKeepCoinBaselineSnapshot(40);C(branchReads==2,"matching window compares branch only");
 BeginOrKeepCoinBaselineSnapshot(41);C(branchReads==4,"changing sequence compares, then captures branch");
 localOriginBinding++;a.ExpireStale(this);C(!a.HasPending&&branchReads==4,"earlier scope mismatch short circuits branch");
 BeginOrKeepCoinBaselineSnapshot(42);for(int i=0;i<1024;i++)BeginOrKeepCoinBaselineSnapshot(42);
 long before=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<8192;i++)BeginOrKeepCoinBaselineSnapshot(42);
 ReuseBytes=GC.GetAllocatedBytesForCurrentThread()-before;C(ReuseBytes==0,"repeated current window allocated");a.ReleasePending();
 QueueCoinBaseline(peer);C(Seq()==1&&coinBaselineDeliveries[1].snapshot.id==1,"queue uses next sequence");
 var first=coinBaselineDeliveries[1];int used=builds;QueueCoinBaseline(peer);C(Seq()==1&&ReferenceEquals(first,coinBaselineDeliveries[1])&&used==builds,"matching delivery is a no-op");
 peer.incarnationId=Guid.NewGuid();QueueCoinBaseline(peer);C(Seq()==2&&coinBaselineDeliveries[1].snapshot.id==2,"new incarnation");
 sessionEpoch++;QueueCoinBaseline(peer);C(Seq()==3,"epoch");wireSessionId=Guid.NewGuid();QueueCoinBaseline(peer);C(Seq()==4,"wire");hostFloorCounter++;QueueCoinBaseline(peer);C(Seq()==5,"floor");
 var peer2=new Peer();QueueCoinBaseline(peer2);C(Seq()==6,"peer object");bytes=null;QueueCoinBaseline(peer);C(Seq()==6,"invalid payload no id");bytes=new byte[]{5};
 SeqField().SetValue(a,ulong.MaxValue-1);QueueCoinBaseline(peer);C(Seq()==ulong.MaxValue&&a.AtSequenceLimit&&coinBaselineDeliveries[1].snapshot.id==ulong.MaxValue,"last valid id");
 used=builds;QueueCoinBaseline(peer2);C(builds==used&&Seq()==ulong.MaxValue&&coinBaselineDeliveries[1].peer==peer,"limit rejection without wrap");
 BeginOrKeepCoinBaselineSnapshot(7);var old=coinBaselineReceiver;coinSnapshotApplying=true;coinSnapshotRevisionBoundary=8;ResetCoinBaselineTransfers();
 C(Seq()==0&&coinBaselineDeliveries.Count==0&&!ReferenceEquals(old,coinBaselineReceiver)&&a.HasPending&&!coinSnapshotApplying&&coinSnapshotRevisionBoundary==0,"reset receiver/sequence but do not eagerly clear pending");
 TickCoinBaselineRecovery(0);C(!a.HasPending,"replaced receiver expires window");requests=0;
 currencyState.coinTerminals.RevisionExhausted=true;
 bool installed=false;currencyState.coinTerminals.AtInstall=delegate{C(Seq()==0&&coinNamespaceInstall.Active==1,"install before namespace/id");installed=true;};
 bytes=null;C(!TryRolloverHostCoins()&&!installed&&coinNamespaceInstall.Active==1&&Seq()==0,"invalid host snapshot");
 bytes=new byte[]{255};bool caught=false;try{TryRolloverHostCoins();}catch(ApplicationException){caught=true;}C(caught&&!installed&&coinNamespaceInstall.Active==1&&Seq()==0,"snapshot constructor before commits");
 bytes=new byte[]{5};currencyState.coinTerminals.AtInstall=delegate{throw new ApplicationException("ledger");};caught=false;try{TryRolloverHostCoins();}catch(ApplicationException){caught=true;}C(caught&&!installed&&coinNamespaceInstall.Active==1&&Seq()==0,"ledger throw before namespace/id");
 // On an isolated peer, fault only the sequence commit after ledger installation.
 // The real namespace must already have advanced, but the saved sequence must not.
 var order=new EtgMultiplayerPlugin();var saved=order.coinBaselineSnapshots;order.currencyState.coinTerminals.RevisionExhausted=true;
 FieldInfo snapshotHolder=typeof(EtgMultiplayerPlugin).GetField("coinBaselineSnapshots",BindingFlags.NonPublic|BindingFlags.Instance);
 order.currencyState.coinTerminals.AtInstall=delegate{C(order.coinNamespaceInstall.Active==1&&order.Seq()==0,"install before namespace/id");snapshotHolder.SetValue(order,null);};
 caught=false;try{order.TryRolloverHostCoins();}catch(NullReferenceException){caught=snapshotHolder.GetValue(order)==null;}finally{snapshotHolder.SetValue(order,saved);}
 C(caught&&order.coinNamespaceInstall.Active==2&&order.Seq()==0,"namespace before id");
 currencyState.coinTerminals.AtInstall=delegate{C(coinNamespaceInstall.Active==1&&Seq()==0,"live ledger before commits");installed=true;};
 nextRolloverSeat=1;C(TryRolloverHostCoins()&&installed&&coinNamespaceInstall.Active==2&&Seq()==1&&nextRolloverSeat==4,"ordered host commits");nextRolloverSeat=0;currencyState.coinTerminals.RevisionExhausted=false;
 BeginOrKeepCoinBaselineSnapshot(7);C(a.HasPending&&!a.HasPayload&&a.MarkNewChunk(Packet(1024)),"out of order first chunk");a.DeferPendingRetry(8);
 BeginOrKeepCoinBaselineSnapshot(7);C(!a.MarkNewChunk(Packet(1024))&&a.MarkNewChunk(Packet(0))&&!a.RetryDue(7.9f)&&a.RetryDue(8),"duplicate keeps timer and bitmap");
 TickCoinBaselineRecovery(7);C(requests==0,"not due");TickCoinBaselineRecovery(8);C(requests==1&&reason=="coin-snapshot-incomplete","retry at boundary");
 BeginOrKeepCoinBaselineSnapshot(8);C(a.MarkNewChunk(Packet(1024)),"sequence supersedes");a.CompletePending(bytes);C(a.HasPayload,"ready payload retained");TickCoinBaselineRecovery(9);C(a.HasPending,"wallet not ready");
 ready=true;bool ran=false;onApply=delegate(byte[] data){C(ReferenceEquals(bytes,data)&&!a.HasPending&&coinSnapshotApplying&&coinSnapshotRevisionBoundary==19,"release before callback");ran=true;throw new ApplicationException("install");};caught=false;try{TickCoinBaselineRecovery(9);}catch(ApplicationException){caught=true;}C(caught&&ran&&!coinSnapshotApplying&&!a.HasPending,"apply finally");
 BeginOrKeepCoinBaselineSnapshot(99);a.CompletePending(bytes);onApply=delegate(byte[] data){C(!a.HasPending&&coinSnapshotApplying&&ReferenceEquals(bytes,data),"successful callback");};TickCoinBaselineRecovery(10);C(!coinSnapshotApplying&&!a.HasPending,"success cleanup");
 Action[] changes={delegate{wireSessionId=Guid.NewGuid();},delegate{sessionEpoch++;},delegate{localOriginBinding++;},delegate{myFloor++;},delegate{branch=Guid.NewGuid();},delegate{coinBaselineReceiver=new CoinBaselineWire.Receiver();}};
 foreach(var change in changes){BeginOrKeepCoinBaselineSnapshot(32);a.CompletePending(bytes);a.ExpireStale(this);C(a.HasPayload,"current scope kept");change();a.ExpireStale(this);C(!a.HasPending,"stale scope expired");}
 BeginOrKeepCoinBaselineSnapshot(10);b.BeginOrKeepCoinBaselineSnapshot(3);bool world=false,reset=false;onWorld=delegate{C(a.HasPending,"world reset precedes release");world=true;};currencyState.coinIncomeProgress.OnReset=delegate{C(!a.HasPending&&world,"release precedes request reset");reset=true;};ClientClear();
 C(reset&&!a.HasPending&&Seq()==1&&b.Seq()==0&&b.coinBaselineSnapshots.HasPending,"cleanup leaves id and other instance alone");
}
}}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649,0414,0219'
$checks=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS #2701 sources=$($files.Count) privateFields=2 holder=1 rawReferences=$([W612]::rawRefs) directWrites(sequence/pending)=$([W612]::writes -join '/') pendingMemberWrites=$([W612]::innerWrites) outsideRawReads/Writes/refOut=0/0/0 mutableEscapes=0 controls=$($bad.Count) strictCSharp5RuntimeChecks=$checks warm8192ReuseBytes=$([EtgMultiplayer.EtgMultiplayerPlugin]::ReuseBytes) pluginFields(Pump/NpcHolder/Namespace/Currency/CoreFile)=$([W612]::Fields($pump))/$([W612]::Fields($t))/$nsPluginFields/$([W612]::Fields($u))/$corePluginFields"
