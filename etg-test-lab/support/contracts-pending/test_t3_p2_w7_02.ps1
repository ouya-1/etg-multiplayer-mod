#requires -Version 7.0
$ErrorActionPreference='Stop'
$src=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
if(Get-ChildItem -LiteralPath $src -Attributes ReparsePoint -Recurse -Force | Select-Object -First 1){throw 'Source reparse point'}
$refs=@([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)+@(Get-ChildItem -LiteralPath (Join-Path $PSHOME ref) -Filter *.dll -File | ForEach-Object FullName)
$opts='/langversion:5','/nowarn:1701,1702,0649,0414,0169'
Add-Type -ReferencedAssemblies $refs -CompilerOptions $opts -TypeDefinition @'
using System;using System.IO;using System.Linq;using System.Collections.Generic;using Microsoft.CodeAnalysis;using Microsoft.CodeAnalysis.CSharp;using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W702Audit {
 const string C="GunSoulResetOwnershipCore";
 static readonly string[] N={"gunSoulReset","gunSoulCompletedSequence","gunSoulRoutine","gunSoulResetOwnership","GunSoulResetPlan"};
 static CSharpParseOptions Opt=new CSharpParseOptions(LanguageVersion.CSharp5);
 static void OK(bool b,string s){if(!b)throw new Exception(s);}
 static string F(SyntaxNode n){return string.Concat(n.DescendantTokens().Select(x=>x.Text));}
 static bool Write(SyntaxNode s){
  while(s.Parent is ParenthesizedExpressionSyntax)s=s.Parent;
  var a=s.Parent as AssignmentExpressionSyntax;var arg=s.Parent as ArgumentSyntax;var pre=s.Parent as PrefixUnaryExpressionSyntax;
  return a!=null&&a.Left==s||arg!=null&&arg.RefKindKeyword.RawKind!=0||s.Parent is PostfixUnaryExpressionSyntax||
   pre!=null&&(pre.IsKind(SyntaxKind.PreIncrementExpression)||pre.IsKind(SyntaxKind.PreDecrementExpression)||pre.IsKind(SyntaxKind.AddressOfExpression));
 }
 static int Scan(SyntaxNode root,ClassDeclarationSyntax c){
  int reads=0;foreach(var id in root.DescendantNodes().OfType<IdentifierNameSyntax>().Where(i=>N.Contains(i.Identifier.Text))){
   if(c!=null&&id.Ancestors().Contains(c))continue;
   SyntaxNode s=id;var m=s.Parent as MemberAccessExpressionSyntax;if(m!=null&&m.Name==s)s=m;
   var path=new List<string>(); while(true){
    OK(!Write(s),"external write/ref/out: "+s+" "+s.GetLocation().GetLineSpan());
    while(s.Parent is ParenthesizedExpressionSyntax)s=s.Parent;
    m=s.Parent as MemberAccessExpressionSyntax;
    if(m==null||m.Expression!=s)break;path.Add(m.Name.Identifier.Text);s=m;
   }
   string p=string.Join(".",path);string n=id.Identifier.Text;
   if(n==N[0]){var b=s.Parent as BinaryExpressionSyntax;
    OK(new[]{"running","worldStarted","waitingForTopology","frame.phase","frame.selected","frame.topologyCut"}.Contains(p)||
      p==""&&b!=null&&(b.IsKind(SyntaxKind.EqualsExpression)||b.IsKind(SyntaxKind.NotEqualsExpression))&&(b.Left==s?b.Right:b.Left).IsKind(SyntaxKind.NullLiteralExpression),"mutable/alias: "+s);reads++;
   }else if(n==N[1])OK(p=="","completion not scalar");
   else if(n==N[3])OK(new[]{"CompletedSequence","View","CapturePoofResetKey","MatchesPoofResetKey","BufferWorldPacket","TryBeginGunSoulReset","TickGunSoulReset","HandleGunSoulReset","HandleGunSoulAck","ClearGunSoulReset","BeginGunSoulWorldRecovery","ReplayGunSoulWorldHistory"}.Contains(p),"owner escape "+s);
   else OK(false,"raw plan/routine "+s);
  }return reads;
 }
 static MethodDeclarationSyntax M(ClassDeclarationSyntax c,string n){return c.Members.OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.Text==n);}
 public static string Run(string src,out string summary){
  var files=Directory.GetFiles(src,"*.cs",SearchOption.AllDirectories);ClassDeclarationSyntax core=null,outer=null;int count=0,owners=0,reads=0;
  foreach(string path in files){
   var r=CSharpSyntaxTree.ParseText(File.ReadAllText(path),Opt,path).GetRoot();
   var c=r.DescendantNodes().OfType<ClassDeclarationSyntax>().SingleOrDefault(x=>x.Identifier.Text==C);
   if(c!=null){count++;core=c;outer=(ClassDeclarationSyntax)c.Parent;OK(!r.ContainsDiagnostics,"Core C#5 syntax");}
   reads+=Scan(r,c);
   foreach(var f in r.DescendantNodes().OfType<FieldDeclarationSyntax>())foreach(var v in f.Declaration.Variables)
    if(v.Identifier.Text==N[3]){owners++;OK(F(f)=="privatereadonlyGunSoulResetOwnershipCoregunSoulResetOwnership=newGunSoulResetOwnershipCore();","owner");}
    else if(N.Contains(v.Identifier.Text))OK(c!=null&&f.Parent==c,"raw field");
  }
  OK(owners==1&&count==1&&core.Modifiers.Any(SyntaxKind.PrivateKeyword)&&core.Modifiers.Any(SyntaxKind.SealedKeyword),"one private owner");
  var vf=outer.Members.OfType<InterfaceDeclarationSyntax>().Single();
  OK(vf.Members.All(m=>m is PropertyDeclarationSyntax&&((PropertyDeclarationSyntax)m).AccessorList.Accessors.Single().IsKind(SyntaxKind.GetAccessorDeclaration)),"mutable view");
  OK(core.Members.OfType<FieldDeclarationSyntax>().Select(F).SequenceEqual(new[]{"privateuintgunSoulCompletedSequence;","privateGunSoulResetPlangunSoulReset;","privateIEnumeratorgunSoulRoutine;"}),"defaults");
  string clear=F(M(core,"ClearGunSoulReset")), begin=F(M(core,"BeginGunSoulWorldRecovery")), replay=F(M(core,"ReplayGunSoulWorldHistory"));
  string detach="gunSoulRoutine=null;plugin.StopCoroutine(routine);((IDisposable)routine).Dispose();";
  OK(clear.Contains("plugin.ClearGunSoulWorldRecovery();if(gunSoulRoutine!=null){IEnumeratorroutine=gunSoulRoutine;"+detach)
   &&clear.IndexOf("player.CurrentInputState=PlayerInputState.AllInput",StringComparison.Ordinal)<clear.IndexOf("gunSoulReset=null",StringComparison.Ordinal)
   &&clear.IndexOf("gunSoulReset=null",StringComparison.Ordinal)<clear.IndexOf("gunSoulCompletedSequence=plugin.gunSoulSequence=0",StringComparison.Ordinal),"clear order");
  OK(begin.Contains(detach)&&replay.Contains("gunSoulReset=replay;try{GunSoulResetRooms(null);}finally{gunSoulReset=previous;}")
   &&replay.Contains("gunSoulCompletedSequence=Math.Max(gunSoulCompletedSequence,frame.sequence);"),"recovery/replay order and max");
  OK(F(M(core,"GunSoulResetRooms")).Contains("finally{plugin.networkRoomLedger.RestoreApply(previous);}"),"ledger finally");
  OK(F(M(core,"GunSoulResetFields")).Contains("TrackGunSoulWorldObject(plugin,step,result,room);plugin.gunSoulResetOwnership.gunSoulReset.steps.Add(step);plugin.gunSoulResetOwnership.gunSoulReset.capturedObjects.Remove(result);"),"capture order");
  OK(F(M(core,"GunSoulRoomShouldReset")).Contains(".steps[plugin.gunSoulResetOwnership.gunSoulReset.stepCursor++]")
   && F(M(core,"GunSoulReplayPlacement")).Contains("plan.steps[plan.stepCursor++]")
   && F(M(core,"GunSoulResetTarget")).Contains(".target=plugin.networkGunSoulBonfire??data.Entrance")
   && F(M(core,"GunSoulResetFade")).Contains(".fadeDuration=duration;plugin.gunSoulResetOwnership.gunSoulReset.fadeHold=hold;"),"world mutation ownership");
  string[] bad={"gunSoulReset.frame.phase++;","X(ref gunSoulReset.running);","X(out gunSoulRoutine);","gunSoulReset.steps.Add(x);","var x=gunSoulReset;","gunSoulResetOwnership=x;","X(out gunSoulCompletedSequence);"};
  foreach(string test in bad){bool caught=false;try{Scan(CSharpSyntaxTree.ParseText("class X{void K(){"+test+"}}",Opt).GetRoot(),null);}catch(Exception){caught=true;}OK(caught,"missed "+test);}
  summary="src="+files.Length+" tracked fields 3->1; external writes/ref/out=0; readonly plan refs="+reads+"; negatives="+bad.Length;
  var take=new[]{"CapturePoofResetKey","MatchesPoofResetKey","BufferWorldPacket","CaptureGunSoulTopology","ClearGunSoulReset","ReplayGunSoulWorldHistory"};
  return string.Join("\n",outer.Members.Where(m=>m!=core))+"\n"+
   core.WithMembers(SyntaxFactory.List(core.Members.Where(m=>!(m is MethodDeclarationSyntax)||take.Contains(((MethodDeclarationSyntax)m).Identifier.Text))));
 }
}
'@
$summary=''
$actual=[W702Audit]::Run($src,[ref]$summary)
$hash=(Get-FileHash -LiteralPath (Join-Path $src 'Networking/EtgMultiplayerGunSoulResetWire.cs') -Algorithm SHA256).Hash
if($hash -ne 'DEB361B9A44CD5316A59F867AAE20B02EC6F085B19AFB313851758928EF8CC11'){throw 'Wire SHA256 changed'}
$head=@'
using System;using System.Collections;using System.Collections.Generic;
public class EtgMultiplayerPlugin {
 static List<string> log=new List<string>();static EtgMultiplayerPlugin current;static bool fail;
 class GameObject{} class RoomHandler{}
 enum PlayerInputState{AllInput}
 class PlayerController{internal PlayerInputState CurrentInputState{set{log.Add("input");}}}
 class GameManager{internal static bool HasInstance=true;internal static GameManager Instance=new GameManager();internal PlayerController PrimaryPlayer=new PlayerController();internal bool PreventPausing{set{log.Add("pause");}}internal void ForceUnpause(){log.Add("unpause");}}
 class Pixelator{internal static Pixelator Instance=new Pixelator();internal void FadeToBlack(float x,bool y){log.Add("fade");}}
 class GunSoulResetWire{internal const byte History=1,Retirements=2;internal class Frame{internal uint sequence,history,topologyCut;internal byte phase,selected,mode;}internal class Step{}}
 class GunSoulWorldTransfer{internal GunSoulResetWire.Frame frame;internal List<GunSoulResetWire.Step> Steps(){return new List<GunSoulResetWire.Step>();}}
 enum DrillRoomOperation{Duplicate,Fallback,CreepyEye,Expand,Shrink,Other}
 class DrillRoomEvent{internal DrillRoomOperation Operation;internal uint Sequence;}
 class Bonfire{internal void ForgetObservation(){log.Add("forget");}internal void DiscardNotification(){log.Add("discard");}internal void ResetSequence(){log.Add("bonfire");}}
 class Recovery{internal float gunSoulWorldRequestAt;internal Dictionary<uint,GunSoulWorldTransfer> gunSoulWorldPending=new Dictionary<uint,GunSoulWorldTransfer>();}
 bool localGunSoulWaiting;uint gunSoulSequence,gunSoulWorldHistoryApplied;RoomHandler networkGunSoulBonfire;IEnumerator gunSoulWorldRecoveryRoutine;
 Bonfire bonfireRecovery=new Bonfire();List<int> gunSoulBonfireReceipts=new List<int>(),gunSoulVisitedRooms=new List<int>();
 HashSet<uint> gunSoulWorldAppliedPlans=new HashSet<uint>();List<GunSoulResetWire.Frame> gunSoulRecoveryResults=new List<GunSoulResetWire.Frame>();
 Recovery gunSoulWorldState=new Recovery();List<DrillRoomEvent> drillRoomHistory=new List<DrillRoomEvent>();
 void ClearGunSoulWorldRecovery(){log.Add("world");}void StopCoroutine(IEnumerator r){Check(Get(this,"gunSoulRoutine")==null,"detach Stop");log.Add("stop");}
 void ApplyGunSoulWorldRetirement(GunSoulResetWire.Step s){}
 static void GunSoulResetRooms(RoomHandler r){Check(current.gunSoulReset.running,"replay running");if(fail)throw new InvalidOperationException();}
 class R:IEnumerator,IDisposable{public bool MoveNext(){return false;}public object Current{get{return null;}}public void Reset(){}public void Dispose(){Check(Get(current,"gunSoulRoutine")==null,"detach Dispose");log.Add("dispose");}}
 const System.Reflection.BindingFlags B=System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
 static object Get(EtgMultiplayerPlugin p,string n){return typeof(GunSoulResetOwnershipCore).GetField(n,B).GetValue(p.gunSoulResetOwnership);}
 static void Set(EtgMultiplayerPlugin p,string n,object o){typeof(GunSoulResetOwnershipCore).GetField(n,B).SetValue(p.gunSoulResetOwnership,o);}
 static object Plan(EtgMultiplayerPlugin p,uint seq){
  var t=typeof(GunSoulResetOwnershipCore).GetNestedType("GunSoulResetPlan",System.Reflection.BindingFlags.NonPublic);
  var plan=Activator.CreateInstance(t,true);t.GetProperty("frame",B).SetValue(plan,new GunSoulResetWire.Frame{sequence=seq,phase=1},null);
  Set(p,"gunSoulReset",plan);return plan;
 }
 static int checks;static void Check(bool x,string s){if(!x)throw new Exception(s);checks++;}
 public static int Run(){
  var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();current=a;
  Check(a.gunSoulReset==null&&a.gunSoulCompletedSequence==0&&Get(a,"gunSoulRoutine")==null,"defaults");
  var plan=Plan(a,1);var t=plan.GetType();var k=a.gunSoulResetOwnership.CapturePoofResetKey();Plan(b,1);
  var f=(GunSoulResetWire.Frame)t.GetProperty("frame",B).GetValue(plan,null);f.phase=3;
  Check(a.gunSoulReset.frame.phase==3&&a.gunSoulResetOwnership.MatchesPoofResetKey(k)&&!b.gunSoulResetOwnership.MatchesPoofResetKey(k)&&!(k is GunSoulResetWire.Frame),"opaque identity");
  t.GetProperty("frame",B).SetValue(plan,new GunSoulResetWire.Frame(),null);Check(!a.gunSoulResetOwnership.MatchesPoofResetKey(k),"replaced frame");
  var p=new byte[]{5};a.gunSoulResetOwnership.BufferWorldPacket(p);p[0]=3;Check(((List<byte[]>)t.GetField("worldPackets",B).GetValue(plan))[0][0]==5,"clone");
  a.drillRoomHistory.Add(new DrillRoomEvent{Operation=DrillRoomOperation.Duplicate,Sequence=6});
  a.drillRoomHistory.Add(new DrillRoomEvent{Operation=DrillRoomOperation.Other,Sequence=8});
  typeof(GunSoulResetOwnershipCore).GetMethod("CaptureGunSoulTopology",B).Invoke(a.gunSoulResetOwnership,new object[]{a,plan});
  Check(a.gunSoulReset.frame.topologyCut==6&&(int)t.GetField("drillCursor",B).GetValue(plan)==2,"topology");
  a.gunSoulSequence=5;Set(a,"gunSoulCompletedSequence",(uint)5);Set(a,"gunSoulRoutine",new R());
  a.gunSoulResetOwnership.ClearGunSoulReset(a);
  Check(string.Join(",",log)=="world,stop,dispose,input,unpause,pause,fade,forget,discard,bonfire"&&a.gunSoulReset==null&&a.gunSoulCompletedSequence==0&&a.gunSoulSequence==0&&b.gunSoulReset!=null,"clear order and isolation");
  Plan(a,8);k=a.gunSoulResetOwnership.CapturePoofResetKey();Set(a,"gunSoulCompletedSequence",(uint)8);
  var tr=new GunSoulWorldTransfer{frame=new GunSoulResetWire.Frame{sequence=7,phase=3,mode=1,history=2}};
  var replay=a.gunSoulResetOwnership.ReplayGunSoulWorldHistory(a,tr,true);fail=true;bool threw=false;
  try{replay.MoveNext();}catch(InvalidOperationException){threw=true;}
  Check(threw&&a.gunSoulResetOwnership.MatchesPoofResetKey(k)&&!a.gunSoulWorldAppliedPlans.Contains(7),"throw restores plan");
  fail=false;replay=a.gunSoulResetOwnership.ReplayGunSoulWorldHistory(a,tr,true);
  Check(replay.MoveNext()&&a.gunSoulResetOwnership.MatchesPoofResetKey(k),"replay restores before yield");
  Check(!replay.MoveNext()&&a.gunSoulCompletedSequence==8&&a.gunSoulWorldHistoryApplied==2,"max completion");
  return checks;
 }
'@
Add-Type -CompilerOptions $opts -TypeDefinition ($head+[Environment]::NewLine+$actual+[Environment]::NewLine+'}')
$n=[EtgMultiplayerPlugin]::Run()
"PASS $summary; C#5 projected Core checks=$n; Wire SHA256 unchanged"
