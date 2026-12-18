#requires -Version 7.0
$ErrorActionPreference='Stop'
$src=(Get-Item -LiteralPath (Join-Path $PSScriptRoot '../../../src')).FullName
$dirs=[Collections.Generic.Stack[IO.DirectoryInfo]]::new()
$dirs.Push([IO.DirectoryInfo]::new($src))
$files=[Collections.Generic.List[string]]::new()
while($dirs.Count){$d=$dirs.Pop();if($d.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "link: $d"};foreach($f in $d.GetFileSystemInfos()){
 if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "link: $f"}
 if($f -is [IO.DirectoryInfo]){$dirs.Push($f)}elseif($f.Extension -ieq '.cs'){$files.Add($f.FullName)}
}}
$refs=@([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)+@(Get-ChildItem -LiteralPath (Join-Path $PSHOME ref) -Filter '*.dll' | ForEach-Object FullName)
$opt='/langversion:5','/nowarn:0649,0414,0169,1701,1702'
Add-Type -ReferencedAssemblies $refs -CompilerOptions $opt -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class GhostW1002Audit {
 const string Core="GhostExplorationAnchorCore", Owner="ghostExplorationAnchor";
 static bool Raw(string n){return n=="ghostDepartureRoom"||n=="ghostMovementBody";}
 static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
 static string Flat(SyntaxNode n){return String.Concat(n.DescendantTokens().Select(t=>t.Text));}
 static bool InCore(SyntaxNode n){var c=n.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault();return c!=null&&c.Identifier.ValueText==Core;}
 static SyntaxNode Parse(string s,string p){return CSharpSyntaxTree.ParseText(s,new CSharpParseOptions(LanguageVersion.CSharp5),p).GetRoot();}
 static void Scan(SyntaxNode r, List<string> ops){
  foreach(var i in r.DescendantNodes().OfType<IdentifierNameSyntax>()){
   var n=i.Identifier.ValueText;if(Raw(n)&&!InCore(i))throw new Exception("external raw read/write/ref/out: "+i.GetLocation().GetLineSpan());
   if(n!=Owner)continue;
   var m=i.Parent as MemberAccessExpressionSyntax;
   Check(m!=null&&m.Expression==i,"owner escape: "+i);
   var caller=i.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();Check(caller!=null,"owner caller");
   ops.Add(caller.Identifier.ValueText+"/"+m.Name.Identifier.ValueText);
  }
 }
 public static string Run(string[] files){
  var pieces=new List<string>();var ops=new List<string>();int owners=0,cores=0,raw=0;
  foreach(string f in files){
   var root=Parse(File.ReadAllText(f),f);Scan(root,ops);
   foreach(var field in root.DescendantNodes().OfType<FieldDeclarationSyntax>())foreach(var v in field.Declaration.Variables){
    var n=v.Identifier.ValueText;if(Raw(n)){raw++;Check(InCore(field)&&Flat(field)=="private"+(n=="ghostDepartureRoom"?"RoomHandler":"SpeculativeRigidbody")+n+";","raw storage");}
    if(n==Owner){owners++;Check(Flat(field)=="privatereadonly"+Core+Owner+"=new"+Core+"();","owner lifetime");pieces.Add(field.ToFullString());}
   }
   foreach(var c in root.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(x=>x.Identifier.ValueText==Core)){
    cores++;Check(c.Modifiers.Any(SyntaxKind.PrivateKeyword)&&c.Modifiers.Any(SyntaxKind.SealedKeyword)&&c.Members.Count==8,"core shape");
    Check(c.Members.OfType<PropertyDeclarationSyntax>().All(p=>p.Type.ToString()=="bool"&&p.AccessorList.Accessors.All(a=>a.IsKind(SyntaxKind.GetAccessorDeclaration))),"mutable getter");
    Check(c.Members.OfType<MethodDeclarationSyntax>().All(m=>(m.ReturnType.ToString()=="bool"||m.ReturnType.ToString()=="void")&&m.ParameterList.Parameters.All(p=>p.Modifiers.Count==0)),"raw escape");
    pieces.Add(c.ToFullString());
   }
   if(Path.GetFileName(f)=="EtgMultiplayerGhostExploration.cs"||Path.GetFileName(f)=="EtgMultiplayerLifecycle.cs"){
    foreach(var m in root.DescendantNodes().OfType<MethodDeclarationSyntax>()){
     var n=m.Identifier.ValueText;
     if(n=="IsPermanentSecretRoom"||n=="ClearGhostExploration"||n=="GhostRoomAllowed")pieces.Add(m.ToFullString());
     if(n=="RestrictGhostMovement")Check(Flat(m).Contains("if(ghostExplorationAnchor.HasDepartureRoom){RoomHandlerinterior=ResolveFootprintRoom(SampleRoomFootprint(gm.PrimaryPlayer),null);ghostExplorationAnchor.ObserveInterior(interior);}PixelCollider"),"footprint admission/order");
     if(n=="ClearGhostExploration")Check(Flat(m).Contains("{ghostExplorationAnchor.DetachMovement(this);if(restoring!=null")&&Flat(m).EndsWith("HideGhostRoom(room,GameManager.Instance.PrimaryPlayer);ghostVisibleRooms.Clear();ghostExplorationAnchor.FinishClear();}"),"detach before presentation; clear visible rooms before anchor");
     if(n=="ApplyCoopDowningNative")Check(Flat(m).Contains("ghostSavedShaderFlag=material.GetVector(\"_SpecialFlags\").x;}ghostExplorationAnchor.ApplyDowning(this,player);player.ClearInputOverride(CoopDownInput);ValidateCoopNative(validate);"),"downing order");
    }
   }
  }
  Check(owners==1&&cores==1&&raw==2&&pieces.Count==5,"ownership/projection");
  var expected=new[]{"GhostRoomAllowed/IsDepartureRoom","RestrictGhostMovement/HasDepartureRoom","RestrictGhostMovement/ObserveInterior","ClearGhostExploration/DetachMovement","ClearGhostExploration/FinishClear","ApplyCoopDowningNative/ApplyDowning"};
  Check(ops.OrderBy(s=>s).SequenceEqual(expected.OrderBy(s=>s)),"outside owner operations");
  foreach(string bad in new[]{"x.ghostDepartureRoom=null;","M(ref ghostMovementBody);","M(out x.ghostDepartureRoom);","var q=ghostExplorationAnchor;"}){
   bool caught=false;try{Scan(Parse("class Mutant{void X(){"+bad+"}}","mutation"),new List<string>());}catch(Exception){caught=true;}Check(caught,"escaped negative: "+bad);
  }
  return String.Join("\n",pieces);
 }
}
'@
$members=[GhostW1002Audit]::Run($files.ToArray())
$code=@'
using System;
using System.Linq;
using System.Collections.Generic;
public sealed class Area { public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; }
public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, SECRET } }
public class RoomHandler { public bool WasEverSecretRoom;public Area area=new Area(); }
public class SpeculativeRigidbody {
 public int listeners;public Action<string> log;
 public event Action MovementRestrictor {add{log("add");cb+=value;listeners++;}remove{log("remove");if(cb!=value)throw new Exception("wrong callback");cb-=value;listeners--;}}
 Action cb;
}
public class PlayerController {public SpeculativeRigidbody b;public Action<string> log;public RoomHandler CurrentRoom;public SpeculativeRigidbody specRigidbody{get{log("body");return b;}}}
public class Anchor { public RoomHandler r;public Action<string> log; public RoomHandler GetAbsoluteRoom(){log("anchor");return r;} }
public class GameManager {public static bool HasInstance=true;public static GameManager Instance=new GameManager();public PlayerController PrimaryPlayer;}
public class Native {public Action<string> log; public void SetValue(object room,bool value){log("native");}}
public class GhostW1002Harness {
 public class EtgMultiplayerPlugin {
'@ + [Environment]::NewLine + $members + [Environment]::NewLine + @'
  Anchor localDownAnchor=new Anchor();
  HashSet<RoomHandler> ghostVisibleRooms=new HashSet<RoomHandler>(),ghostExploredRooms=new HashSet<RoomHandler>();
  Native GhostRoomNativeVisible=new Native();
  Action<string> log; bool duringClear; SpeculativeRigidbody clearing;
  void RestrictGhostMovement(){}
  void ShowGhostRoom(RoomHandler room,PlayerController who,bool restore){Check(restore&&duringClear&&ghostExplorationAnchor.HasDepartureRoom&&clearing.listeners==0,"restore state");log("show");}
  void HideGhostRoom(RoomHandler room,PlayerController who){Check(duringClear&&ghostExplorationAnchor.HasDepartureRoom&&clearing.listeners==0,"hide state");ghostVisibleRooms.Remove(room);log("hide");}
  static int checks;static void Check(bool b,string s){if(!b)throw new Exception(s);checks++;}
  public static int Exercise(){
   var events=new List<string>();Action<string> log=events.Add;
   var p=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin();var core=p.ghostExplorationAnchor;
   var nativeBody=typeof(GhostExplorationAnchorCore).GetField("ghostMovementBody",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
   Check(nativeBody.GetValue(core)==null&&nativeBody.GetValue(q.ghostExplorationAnchor)==null&&!core.HasDepartureRoom&&!q.ghostExplorationAnchor.HasDepartureRoom,"defaults");
   var a=new SpeculativeRigidbody{log=log};var b=new SpeculativeRigidbody{log=log};var c=new SpeculativeRigidbody{log=log};
   var secret=new RoomHandler{WasEverSecretRoom=true};var hidden=new RoomHandler();hidden.area.PrototypeRoomCategory=PrototypeDungeonRoom.RoomCategory.SECRET;
   var plain=new RoomHandler();var who=new PlayerController{log=log,b=a,CurrentRoom=secret};
   p.localDownAnchor.log=q.localDownAnchor.log=p.GhostRoomNativeVisible.log=p.log=log;
   p.localDownAnchor.r=secret;core.ApplyDowning(p,who);Check(String.Join(",",events)=="body,add,anchor"&&p.GhostRoomAllowed(secret)&&!p.GhostRoomAllowed(plain),"first down");
   events.Clear();who.b=b;p.localDownAnchor.r=hidden;core.ApplyDowning(p,who);Check(String.Join(",",events)=="remove,body,add,anchor"&&a.listeners==0&&b.listeners==1&&p.GhostRoomAllowed(hidden),"replace/order");
   core.ObserveInterior(null);core.ObserveInterior(hidden);Check(p.GhostRoomAllowed(hidden),"edge/same");
   core.ObserveInterior(plain);Check(!core.HasDepartureRoom&&!p.GhostRoomAllowed(hidden),"left");
   p.localDownAnchor.r=plain;core.ApplyDowning(p,who);Check(!core.HasDepartureRoom&&b.listeners==1,"ordinary");
   p.localDownAnchor.r=null;core.ApplyDowning(p,who);Check(!core.HasDepartureRoom,"no room");
   p.localDownAnchor.r=secret;core.ApplyDowning(p,who);who.b=c;q.localDownAnchor.r=hidden;q.ghostExplorationAnchor.ApplyDowning(q,who);
   Check(p.GhostRoomAllowed(secret)&&!p.GhostRoomAllowed(hidden)&&q.GhostRoomAllowed(hidden)&&!q.GhostRoomAllowed(secret),"isolated");
   // A failing native lookup happens after both movement operations, before overwriting the old anchor.
   who.b=a;p.localDownAnchor.log=delegate(string s){throw new InvalidOperationException("lookup");};bool failed=false;
   try{core.ApplyDowning(p,who);}catch(InvalidOperationException){failed=true;}
   Check(failed&&p.GhostRoomAllowed(secret)&&b.listeners==0&&a.listeners==1,"lookup failure is not rolled back");
   p.localDownAnchor.log=log;who.b=b;core.ApplyDowning(p,who);
   GameManager.Instance.PrimaryPlayer=who;p.ghostVisibleRooms.Add(secret);p.ghostVisibleRooms.Add(plain);p.ghostExploredRooms.Add(plain);
   p.duringClear=true;p.clearing=b;p.GhostRoomNativeVisible.log=delegate(string s){throw new InvalidOperationException("visibility");};failed=false;
   try{p.ClearGhostExploration(who);}catch(InvalidOperationException){failed=true;}
   Check(failed&&nativeBody.GetValue(core)==null&&b.listeners==0&&core.HasDepartureRoom&&p.ghostVisibleRooms.Count==2,"native restore failed before remaining cleanup");
   p.GhostRoomNativeVisible.log=log;core.ApplyDowning(p,who);events.Clear();p.ClearGhostExploration(who);
   Check(String.Join(",",events)=="remove,show,native,hide"&&p.ghostVisibleRooms.Count==0&&nativeBody.GetValue(core)==null&&!core.HasDepartureRoom&&p.GhostRoomAllowed(plain),"clear");
   Check(q.ghostExplorationAnchor.HasDepartureRoom&&c.listeners==1&&q.GhostRoomAllowed(hidden),"peer unchanged");
   events.Clear();p.ClearGhostExploration();Check(events.Count==0,"repeat clear");
   return checks;
  }
 }
}
'@
Add-Type -CompilerOptions $opt -TypeDefinition $code
$n=[GhostW1002Harness+EtgMultiplayerPlugin]::Exercise()
"PASS W10-02 src=$($files.Count) owners=1 raw-fields=2 outside-read/write/ref/out=0 owner-sites=6 negatives=4 runtime-checks=$n C#5/in-memory"

