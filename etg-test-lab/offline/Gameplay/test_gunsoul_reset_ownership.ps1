#requires -Version 7.0
param([switch]$MutateRunningGate)
$ErrorActionPreference='Stop'
$src=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
if(Get-ChildItem -LiteralPath $src -Attributes ReparsePoint -Recurse -Force | Select-Object -First 1){throw 'Source reparse point'}
$refs=@([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)+@(Get-ChildItem -LiteralPath (Join-Path $PSHOME ref) -Filter *.dll -File | ForEach-Object FullName)
$opts='/langversion:5','/nowarn:1701,1702,0649,0414,0169'
Add-Type -ReferencedAssemblies $refs -CompilerOptions $opts -TypeDefinition @'
using System;using System.IO;using System.Linq;using System.Collections.Generic;using Microsoft.CodeAnalysis;using Microsoft.CodeAnalysis.CSharp;using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W702Audit {
 // Audit non-owner code without depending on the service layout.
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
    OK((p=="" && s.ToString()=="owner.gunSoulReset" && s.Ancestors().OfType<PropertyDeclarationSyntax>().Any(prop=>prop.Identifier.ValueText=="ResetView")) || new[]{"running","worldStarted","waitingForTopology","frame.phase","frame.selected","frame.topologyCut"}.Contains(p)||
      p==""&&b!=null&&(b.IsKind(SyntaxKind.EqualsExpression)||b.IsKind(SyntaxKind.NotEqualsExpression))&&(b.Left==s?b.Right:b.Left).IsKind(SyntaxKind.NullLiteralExpression),"mutable/alias: "+s);reads++;
   }else if(n==N[1])OK(p=="","completion not scalar");
   else if(n==N[3])OK(new[]{"Sequence","CompletedSequence","View","CapturePoofResetKey","MatchesPoofResetKey","BufferWorldPacket","TryBeginGunSoulReset","TickGunSoulReset","HandleGunSoulReset","HandleGunSoulResetFrame","HandleGunSoulAck","ClearGunSoulReset","BeginGunSoulWorldRecovery","ReplayGunSoulWorldHistory"}.Contains(p),"owner escape "+s);
   else OK(false,"raw plan/routine "+s);
  }return reads;
 }
 static MethodDeclarationSyntax M(ClassDeclarationSyntax c,string n){return c.Members.OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.Text==n);}
  static void NoService(SyntaxNode root){
   foreach(var f in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
    if(f.Declaration.Type.DescendantTokens().Any(x=>x.ValueText=="GunSoulResetOwnershipService"))
     OK(!f.Modifiers.Any(x=>x.IsKind(SyntaxKind.InternalKeyword)||x.IsKind(SyntaxKind.PublicKeyword)||x.IsKind(SyntaxKind.ProtectedKeyword)),"service field exposure: "+f.Declaration.Variables);
   foreach(var p in root.DescendantNodes().OfType<PropertyDeclarationSyntax>())
    OK(!p.Type.DescendantTokens().Any(x=>x.ValueText=="GunSoulResetOwnershipService"),"service exposure: "+p.Identifier);
   foreach(var m in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
    OK(!m.ReturnType.DescendantTokens().Any(x=>x.ValueText=="GunSoulResetOwnershipService"),"service exposure: "+m.Identifier);
  }
  public static string Run(string src,bool mutateRunningGate,out string summary){
   var files=Directory.GetFiles(src,"*.cs",SearchOption.AllDirectories);
   ClassDeclarationSyntax core=null,bridge=null;StructDeclarationSyntax host=null;SyntaxNode facade=null,defs=null;int reads=0;
   foreach(string file in files){
    var root=CSharpSyntaxTree.ParseText(File.ReadAllText(file),Opt,file).GetRoot();
    var svc=root.DescendantNodes().OfType<ClassDeclarationSyntax>().SingleOrDefault(x=>x.Identifier.ValueText=="GunSoulResetOwnershipService");
    if(svc!=null){core=svc;defs=root;}
    var h=root.DescendantNodes().OfType<StructDeclarationSyntax>().SingleOrDefault(x=>x.Identifier.ValueText=="GunSoulResetHost");
    if(h!=null){host=h;facade=root;bridge=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="GunSoulResetOwnershipCore");}
    NoService(root);reads+=Scan(root,svc);
   }
   var view=defs.DescendantNodes().OfType<InterfaceDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="GunSoulResetReadView");
   var fv=defs.DescendantNodes().OfType<StructDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="GunSoulResetFrameView");
   OK(view.Members.All(m=>m is PropertyDeclarationSyntax&&((PropertyDeclarationSyntax)m).AccessorList.Accessors.Single().IsKind(SyntaxKind.GetAccessorDeclaration)),"read view exposes mutation");
   var seq=core.Members.OfType<PropertyDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="Sequence");
   OK(seq.Type.ToString()=="uint"&&seq.AccessorList.Accessors.Single().IsKind(SyntaxKind.GetAccessorDeclaration),"sequence writable");
   var rv=host.Members.OfType<PropertyDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="ResetView");
   OK(rv.Type.ToString().Split('.').Last()=="GunSoulResetReadView"&&rv.AccessorList.Accessors.Single().IsKind(SyntaxKind.GetAccessorDeclaration),"mutable host view");
   string begin=F(core.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="BeginGunSoulWorldRecovery"&&m.ParameterList.Parameters[0].Type.ToString()=="GunSoulResetHost"));
   OK(begin.Contains("gunSoulRoutine=null;host.World.StopRoutine(routine);((IDisposable)routine).Dispose();"),"recovery detach before stop/dispose");
   OK(F(M(core,"GunSoulReplayPlacement")).Contains("plan.steps[plan.stepCursor++]"),"placement cursor");
   string fields=F(M(core,"GunSoulResetFields"));OK(fields.Contains("host.TrackObject(step,result,room);plan.steps.Add(step);plan.capturedObjects.Remove(result);"),"track/add/remove");
   string bridgeFields=F(M(bridge,"GunSoulResetFields"));OK(bridgeFields.Contains("room.HandleFields(placed,result);EtgMultiplayer.GunSoulResetOwnershipService.GunSoulResetFields(Current,room,placed,result);"),"HandleFields before Current");
   string[] bad={"gunSoulReset.frame.phase++;","X(ref gunSoulReset.running);","X(out gunSoulRoutine);","gunSoulReset.steps.Add(x);","var x=gunSoulReset;","gunSoulResetOwnership=x;","X(out gunSoulCompletedSequence);"};
   foreach(string test in bad){bool caught=false;try{Scan(CSharpSyntaxTree.ParseText("class X{void K(){"+test+"}}",Opt).GetRoot(),null);}catch(Exception e){caught=e.Message.StartsWith("external write/ref/out")||e.Message.StartsWith("mutable/alias")||e.Message.StartsWith("raw plan/routine")||e.Message.StartsWith("owner escape");}OK(caught,"missed "+test);}
   bool escaped=false;try{NoService(CSharpSyntaxTree.ParseText("struct Host {internal GunSoulResetOwnershipService Service {get {return owner.gunSoulResetOwnership;}}}",Opt).GetRoot());}catch(Exception e){escaped=e.Message.StartsWith("service exposure");}OK(escaped,"service exposure mutant survived");
   Scan(CSharpSyntaxTree.ParseText("class X{void K(){var s=gunSoulResetOwnership.Sequence;gunSoulResetOwnership.HandleGunSoulResetFrame(owner,frame);}}",Opt).GetRoot(),null);
   var take=new[]{"CapturePoofResetKey","MatchesPoofResetKey","BufferWorldPacket","CaptureGunSoulTopology","ClearGunSoulReset","ReplayGunSoulWorldHistory","RunningPlan","GunSoulResetRooms","GunSoulRoomShouldReset","GunSoulResetObjects","GunSoulResetTarget","GunSoulResetFade"};
   var fixture=core.WithMembers(SyntaxFactory.List(core.Members.Where(m=>!(m is MethodDeclarationSyntax)||take.Contains(((MethodDeclarationSyntax)m).Identifier.ValueText))));
   var owner=facade.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText=="gunSoulResetOwnership"));
   var nonAccess=owner.Modifiers.Where(t=>!t.IsKind(SyntaxKind.PrivateKeyword));
   var leaked=owner.WithModifiers(SyntaxFactory.TokenList(nonAccess).Insert(0,SyntaxFactory.Token(SyntaxKind.InternalKeyword)));
   bool fieldEscaped=false;try{NoService(facade.ReplaceNode(owner,leaked));}catch(Exception e){fieldEscaped=e.Message.StartsWith("service field exposure:");}OK(fieldEscaped,"internal service field mutant survived");
   summary="src="+files.Length+" readonly refs="+reads+"; alias/ref/out/write negatives="+bad.Length+"; service return/field negatives=1+1; allowed owner reads/calls=2";
   if(mutateRunningGate){
    var gate=M(fixture,"RunningPlan").DescendantNodes().OfType<BinaryExpressionSyntax>().Single(x=>x.IsKind(SyntaxKind.LogicalAndExpression)&&F(x.Right)=="plan.running");
    fixture=fixture.ReplaceNode(gate,gate.Left);
   }
   var plugin=(ClassDeclarationSyntax)owner.Parent;
   var props=plugin.Members.OfType<PropertyDeclarationSyntax>().Where(p=>new[]{"gunSoulSequence","gunSoulCompletedSequence","gunSoulReset"}.Contains(p.Identifier.ValueText));
   var hMembers=host.Members.Where(m=>m is ConstructorDeclarationSyntax||m is FieldDeclarationSyntax||m==rv);
   return view+"\n"+fv+"\n"+fixture+"\npublic partial class EtgMultiplayerPlugin {"+owner+"\n"+string.Join("\n",props)+"\ninternal partial struct GunSoulResetHost {"+string.Join("\n",hMembers)+"}}";
  }
}
'@
$summary=''
$actual=[W702Audit]::Run($src,$MutateRunningGate.IsPresent,[ref]$summary)
$head=@'
using System;using System.Collections;using System.Collections.Generic;using System.Reflection;
namespace EtgMultiplayer { using GunSoulResetHost=EtgMultiplayerPlugin.GunSoulResetHost;
internal class GameObject{public T GetComponent<T>() where T:class { return null; }}
internal class AIActor{}
internal struct IntVector2 {internal int x,y;internal IntVector2(int x,int y){this.x=x;this.y=y;}}
internal class DungeonPlaceableBehaviour:GameObject{internal Action during;internal GameObject value=new GameObject();public GameObject InstantiateObject(RoomHandler room,IntVector2 loc,bool defer){during();return value;}}
internal class PrototypeDungeonRoom{internal enum RoomCategory{BOSS,Other}}
internal class Area {internal IntVector2 basePosition;internal PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;}
internal class RoomHandler{internal enum VisibilityStatus{OBSCURED,OPEN} internal VisibilityStatus visibility;internal Area area=new Area();internal Action reset;public void ResetPredefinedRoomLikeDarkSouls(){reset();}}
internal class DungeonData{internal RoomHandler Entrance;internal RoomHandler GetAbsoluteRoomFromPosition(IntVector2 p){return Entrance;}}
internal class Dungeon{internal DungeonData data=new DungeonData();}
internal enum PlayerInputState{AllInput}
internal class PlayerController{internal RoomHandler CurrentRoom;internal PlayerInputState CurrentInputState{set{EtgMultiplayerPlugin.log.Add("input");}}}
internal class GameManager{internal static bool HasInstance=true;internal static GameManager Instance=new GameManager();internal PlayerController PrimaryPlayer=new PlayerController();internal Dungeon Dungeon=new Dungeon();internal bool PreventPausing{set{EtgMultiplayerPlugin.log.Add("pause");}}internal void ForceUnpause(){EtgMultiplayerPlugin.log.Add("unpause");}}
internal class Pixelator{internal static Pixelator Instance=new Pixelator();internal void FadeToBlack(float x,bool y,float hold=0){EtgMultiplayerPlugin.log.Add("fade");}}
internal static class GunSoulResetWire{internal const byte History=1,Retirements=2;internal class Frame{internal uint sequence,history,topologyCut;internal byte phase,selected,mode;}internal class Step{internal int kind,spawnKind;internal short x,y,locationX,locationY;internal bool rewarded,reset;}}
internal enum DrillRoomOperation{Duplicate,Fallback,CreepyEye,Expand,Shrink,Other}internal class DrillRoomEvent{internal DrillRoomOperation Operation;internal uint Sequence;}
public partial class EtgMultiplayerPlugin{
 internal static List<string> log=new List<string>();internal bool client,applying;internal uint hist;internal RoomHandler bonfire;
 internal List<DrillRoomEvent> drill=new List<DrillRoomEvent>(); internal HashSet<uint> applied=new HashSet<uint>();internal List<GunSoulResetWire.Frame> results=new List<GunSoulResetWire.Frame>();
 internal class GunSoulWorldTransfer{internal GunSoulResetWire.Frame frame;internal List<GunSoulResetWire.Step> Steps(){return new List<GunSoulResetWire.Step>{new GunSoulResetWire.Step{kind=1,reset=true,rewarded=true}};}}
 internal partial struct GunSoulResetHost{
  internal bool IsClient{get{return owner.client;}}internal GunSoulResetHost World{get{return this;}}internal RoomHandler BonfireRoom{get{return owner.bonfire;}}
  internal int TopologyCount{get{return owner.drill.Count;}}internal DrillRoomEvent TopologyAt(int i){return owner.drill[i];}
  internal void ClearWorldRecovery(){log.Add("world");}internal void ClearPlayerAndBonfire(){log.Add("player/bonfire");}
  internal void StopRoutine(IEnumerator x){C(owner.Get("gunSoulRoutine")==null,"detach Stop");log.Add("stop");}
  internal bool PlanApplied(uint seq){return owner.applied.Contains(seq);}internal void MarkPlanApplied(uint seq){owner.applied.Add(seq);}
  internal void Retire(GunSoulResetWire.Step s){}internal List<GunSoulResetWire.Frame> Results{get{return owner.results;}}
  internal void RecordAppliedHistory(uint n){owner.hist=n;}internal void FinishReplay(){log.Add("finish");}
  internal bool BeginRoomApply(){bool old=owner.applying;owner.applying=true;return old;}internal void RestoreRoomApply(bool b){owner.applying=b;log.Add("ledger");}
  internal bool Visited(RoomHandler r){return false;}internal void RetireRoomEnemies(RoomHandler r){}
  internal static void SetReward(RoomHandler r,bool b){log.Add("reward:"+b);}internal static bool RoomReward(RoomHandler r){return false;}
 }
 class R:IEnumerator,IDisposable{internal EtgMultiplayerPlugin p;public bool MoveNext(){return false;}public object Current{get{return null;}} public void Reset(){}public void Dispose(){C(p.Get("gunSoulRoutine")==null,"detach Dispose");log.Add("dispose");}}
 const BindingFlags B=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
 object Get(string name){return gunSoulResetOwnership.GetType().GetField(name,B).GetValue(gunSoulResetOwnership);}
 void Set(string name,object x){gunSoulResetOwnership.GetType().GetField(name,B).SetValue(gunSoulResetOwnership,x);}
 object Plan(uint sequence,bool running){var t=gunSoulResetOwnership.GetType().GetNestedType("GunSoulResetPlan",BindingFlags.NonPublic);var plan=Activator.CreateInstance(t,true);t.GetProperty("frame",B).SetValue(plan,new GunSoulResetWire.Frame{sequence=sequence,phase=1},null);t.GetField("running",B).SetValue(plan,running);Set("gunSoulReset",plan);return plan;}
 static object Field(object obj,string name){return obj.GetType().GetField(name,B).GetValue(obj);}
 static int checks;static void C(bool value,string name){if(!value)throw new Exception(name);checks++;}
 public static int Run(){
  var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();var h=new GunSoulResetHost(a);var hb=new GunSoulResetHost(b);
  C(new GunSoulResetHost(null).ResetView==null&&h.ResetView==null&&a.gunSoulCompletedSequence==0&&a.Get("gunSoulRoutine")==null,"defaults");
  var plan=a.Plan(1,true);var other=b.Plan(1,false);C(ReferenceEquals(h.ResetView,plan)&&ReferenceEquals(hb.ResetView,other)&&h.ResetView.running&&!hb.ResetView.running,"live read/isolation");
  var key=a.gunSoulResetOwnership.CapturePoofResetKey();var t=plan.GetType();var f=(GunSoulResetWire.Frame)t.GetProperty("frame",B).GetValue(plan,null);f.phase=3;
  C(a.gunSoulReset.frame.phase==3&&a.gunSoulResetOwnership.MatchesPoofResetKey(key)&&!b.gunSoulResetOwnership.MatchesPoofResetKey(key)&&!(key is GunSoulResetWire.Frame),"opaque identity");
  t.GetProperty("frame",B).SetValue(plan,new GunSoulResetWire.Frame(),null);C(!a.gunSoulResetOwnership.MatchesPoofResetKey(key),"replaced frame");
  byte[] packet={5};a.gunSoulResetOwnership.BufferWorldPacket(packet);packet[0]=3;C(((List<byte[]>)Field(plan,"worldPackets"))[0][0]==5,"packet clone");
  a.drill.Add(new DrillRoomEvent{Operation=DrillRoomOperation.Duplicate,Sequence=6});a.drill.Add(new DrillRoomEvent{Operation=DrillRoomOperation.Other,Sequence=8});
  a.gunSoulResetOwnership.GetType().GetMethod("CaptureGunSoulTopology",B).Invoke(a.gunSoulResetOwnership,new object[]{h,plan});C(h.ResetView.frame.topologyCut==6&&(int)Field(plan,"drillCursor")==2,"topology");
  var room=new RoomHandler();var entrance=new RoomHandler();var data=GameManager.Instance.Dungeon.data;data.Entrance=entrance;a.bonfire=room;
  C(GunSoulResetOwnershipService.GunSoulResetTarget(h,data)==room&&ReferenceEquals(Field(plan,"target"),room),"active plan bonfire");
  b.bonfire=new RoomHandler();var inactiveTarget=new RoomHandler();t.GetField("target",B).SetValue(other,inactiveTarget);
  var fallback=GunSoulResetOwnershipService.GunSoulResetTarget(hb,data);
  C(ReferenceEquals(Field(other,"target"),inactiveTarget),"inactive plan target changed");
  C(ReferenceEquals(fallback,entrance),"inactive plan did not use entrance");
  GunSoulResetOwnershipService.GunSoulResetFade(h,Pixelator.Instance,.25f,true,.4f);C((float)Field(plan,"fadeDuration")==.25f&&(float)Field(plan,"fadeHold")==.4f&&log.Count==0,"fade");
  var prefab=new DungeonPlaceableBehaviour();object next=null;prefab.during=delegate {next=a.Plan(2,true);};
  GunSoulResetOwnershipService.GunSoulResetObjects(h,prefab,room,new IntVector2(2,3),false);
  C(((IDictionary)Field(plan,"capturedObjects")).Count==0&&((IDictionary)Field(next,"capturedObjects")).Contains(prefab.value)&&((IDictionary)Field(other,"capturedObjects")).Count==0,"replacement during native callback");
  prefab.value=new GameObject();prefab.during=delegate{a.Set("gunSoulReset",null);};GunSoulResetOwnershipService.GunSoulResetObjects(h,prefab,room,new IntVector2(),false);
  C(h.ResetView==null&&!((IDictionary)Field(next,"capturedObjects")).Contains(prefab.value),"clear during native callback");
  a.Plan(5,true);a.Set("gunSoulSequence",5u);a.Set("gunSoulCompletedSequence",5u);a.Set("gunSoulRoutine",new R{p=a});a.gunSoulResetOwnership.ClearGunSoulReset(h);
  C(string.Join(",",log)=="world,stop,dispose,input,unpause,pause,fade,player/bonfire"&&a.gunSoulSequence==0&&a.gunSoulCompletedSequence==0&&a.gunSoulReset==null&&ReferenceEquals(hb.ResetView,other),"clear order and isolation");log.Clear();
  a.client=true;a.Plan(8,true);key=a.gunSoulResetOwnership.CapturePoofResetKey();a.Set("gunSoulCompletedSequence",8u);
  var tr=new GunSoulWorldTransfer{frame=new GunSoulResetWire.Frame{sequence=7,phase=3,mode=1,history=2}};
  bool fail=true;entrance.reset=delegate{C(a.applying&&h.ResetView.running,"replay running");if(fail)throw new InvalidOperationException();C(GunSoulResetOwnershipService.GunSoulRoomShouldReset(h,entrance),"cursor reset");};
  var replay=a.gunSoulResetOwnership.ReplayGunSoulWorldHistory(a,tr,true);bool threw=false;try{replay.MoveNext();}catch(InvalidOperationException){threw=true;}
  C(threw&&!a.applying&&log.Contains("ledger")&&a.gunSoulResetOwnership.MatchesPoofResetKey(key)&&!a.applied.Contains(7),"throw restores plan and ledger");
  fail=false;replay=a.gunSoulResetOwnership.ReplayGunSoulWorldHistory(a,tr,true);
  C(replay.MoveNext()&&!a.applying&&a.applied.Contains(7)&&log.Contains("reward:True")&&a.gunSoulResetOwnership.MatchesPoofResetKey(key),"restore before yield");
  C(!replay.MoveNext()&&a.gunSoulCompletedSequence==8&&a.hist==2&&a.results.Count==1&&log.Contains("finish"),"max completion");
  return checks;
 }
}
'@
Add-Type -CompilerOptions $opts -TypeDefinition ($head+[Environment]::NewLine+$actual+[Environment]::NewLine+'}')
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS $summary; production C#5 projected runtime checks=$n"
