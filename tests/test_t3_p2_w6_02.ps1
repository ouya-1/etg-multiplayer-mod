#requires -Version 7.0
$ErrorActionPreference='Stop'
$src=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$refs=@([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)+@(Get-ChildItem -LiteralPath (Join-Path $PSHOME ref) -Filter *.dll -File | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W602Audit {
 static string[] names={"clonePreparationPending","preparedCloneFloor","localCloneSlot"};
 const string C="CloneFloorPreparationCore",H="cloneFloorPreparation";
 static CSharpParseOptions opt=new CSharpParseOptions(LanguageVersion.CSharp5);
 static void OK(bool b,string s){if(!b)throw new Exception(s);}
 static string F(SyntaxNode n){return string.Concat(n.DescendantTokens().Select(t=>t.Text));}
 static string Target(ExpressionSyntax e){var p=e as ParenthesizedExpressionSyntax;if(p!=null)return Target(p.Expression);var m=e as MemberAccessExpressionSyntax;if(m!=null)return m.Name.Identifier.ValueText;var id=e as IdentifierNameSyntax;return id==null?"":id.Identifier.ValueText;}
 static void Scan(SyntaxNode r,ClassDeclarationSyntax core,int[] w){
  foreach(var n in r.DescendantNodes()){
   var a=n as AssignmentExpressionSyntax;var arg=n as ArgumentSyntax;var pre=n as PrefixUnaryExpressionSyntax;var post=n as PostfixUnaryExpressionSyntax;
   bool alias=arg!=null&&arg.RefKindKeyword.RawKind!=0;
   ExpressionSyntax e=a!=null?a.Left:alias?arg.Expression:pre!=null&&(pre.IsKind(SyntaxKind.PreIncrementExpression)||pre.IsKind(SyntaxKind.PreDecrementExpression)||pre.IsKind(SyntaxKind.AddressOfExpression))?pre.Operand:post!=null?post.Operand:null;
   if(e==null)continue;int k=Array.IndexOf(names,Target(e));if(k<0)continue;
   OK(!alias&&core!=null&&n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()==core,"external write/ref/out: "+e+" "+n.GetLocation().GetLineSpan());w[k]++;
  }
 }
 static MethodDeclarationSyntax M(ClassDeclarationSyntax c,string name){return c.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText==name);}
 public static string Project(string src,out string summary){
  var files=Directory.GetFiles(src,"*.cs",SearchOption.AllDirectories);int[] w=new int[3];var readers=new List<string>();int owners=0,cores=0;
  string members="",reset="";foreach(string f in files){
   var root=CSharpSyntaxTree.ParseText(File.ReadAllText(f),opt,f).GetRoot();var classes=root.DescendantNodes().OfType<ClassDeclarationSyntax>();
   var c=classes.SingleOrDefault(x=>x.Identifier.ValueText==C);Scan(root,c,w);
   foreach(var g in classes.SelectMany(x=>x.Members.OfType<FieldDeclarationSyntax>())){
    if(F(g.Declaration.Type)==C){owners++;OK(F(g)=="privatereadonly"+C+H+"=new"+C+"();","owner");}
    if(g.Declaration.Variables.Any(v=>names.Contains(v.Identifier.ValueText)))OK(c!=null&&g.Parent==c,"duplicate backing field");
   }
   string file=Path.GetFileName(f);
   if(c!=null){
    cores++;OK(!root.ContainsDiagnostics&&file=="EtgMultiplayerClone.cs"&&c.Modifiers.Any(SyntaxKind.PrivateKeyword)&&c.Modifiers.Any(SyntaxKind.SealedKeyword),"core");
    var shape=c.Members.OfType<FieldDeclarationSyntax>().Select(F).ToArray();
    OK(shape.SequenceEqual(new[]{"privateboolclonePreparationPending;","privateintpreparedCloneFloor=-1;","privatebytelocalCloneSlot;"}),"closed scalar state");
    var methods=c.Members.OfType<MethodDeclarationSyntax>().ToArray();
    OK(methods.All(m=>(F(m.ReturnType)=="void"||F(m.ReturnType)=="bool")&&m.ParameterList.Parameters.All(arg=>arg.Modifiers.Count==0&&(F(arg.Type)=="int"||F(arg.Type)=="byte"))),"mutable escape");
    OK(F(c.Members.OfType<PropertyDeclarationSyntax>().Single())=="internalboolPending{get{returnclonePreparationPending;}}","pending view");
    OK(F(M(c,"RecordSelection").Body)=="{preparedCloneFloor=floor;localCloneSlot=selected;}"&&F(M(c,"ResetRunSelection").Body)=="{preparedCloneFloor=-1;localCloneSlot=0;}","record/reset order");
    var p=(ClassDeclarationSyntax)c.Parent;var view=p.Members.OfType<PropertyDeclarationSyntax>().Single(x=>x.Identifier.ValueText==names[0]);
    OK(F(view)=="privateboolclonePreparationPending{get{returncloneFloorPreparation.Pending;}}","exact getter");
    var prepare=M(p,"PrepareLocalClone");string s=F(prepare);
    OK(s.Contains("try{cloneFloorPreparation.RecordSelection(floor,selected);localCloneWaiting=false;cloneFloorPreparation.BeginPending();"),"prepare order");
    OK(s.Contains("finally{booldisposed=false;try{IDisposabledisposable=effectasIDisposable;if(disposable!=null)disposable.Dispose();disposed=true;}finally{cloneFloorPreparation.EndPending();clonePreparationRoutine=null;if(!completed||!disposed){cloneFloorPreparation.ReleaseFailedSlot();teamCloneSlot=0;cloneFloorPreparation.ForgetFailedFloor();"),"finally order/guard");
    var owner=p.Members.OfType<FieldDeclarationSyntax>().Single(x=>F(x.Declaration.Type)==C);
    members=owner.ToString()+"\n"+view+"\n"+c+"\n"+prepare;
   }else{
    foreach(var id in root.DescendantNodes().OfType<IdentifierNameSyntax>().Where(x=>names.Contains(x.Identifier.ValueText))){
     OK(id.Identifier.ValueText==names[0],"raw identity read");readers.Add(file);
    }
   }
   if(file=="EtgMultiplayerLifecycle.cs"){var p=classes.Single(x=>x.Identifier.ValueText=="EtgMultiplayerPlugin");var st=M(p,"ResetCoopSession").Body.Statements;int i=Array.FindIndex(st.ToArray(),x=>F(x)=="cloneFloorPreparation.EndPending();");OK(i>=0,"reset missing");var slice=st.Skip(i).Take(4).ToArray();OK(string.Concat(slice.Select(F))=="cloneFloorPreparation.EndPending();localCloneWaiting=false;cloneFloorPreparation.ResetRunSelection();teamCloneSlot=0;","reset order");reset=string.Join("\n",slice.Select(x=>x.ToString()));}
  }
  OK(owners==1&&cores==1&&w.SequenceEqual(new[]{2,3,3}),"owner/writes: "+string.Join("/",w));
  OK(readers.OrderBy(x=>x).SequenceEqual(new[]{"EtgMultiplayerCheckpointTransfer.cs","EtgMultiplayerFloors.cs","EtgMultiplayerPitSweep.cs"}),"external readers: "+string.Join("/",readers));
  string[] bad={"x.preparedCloneFloor++;","F(ref x.localCloneSlot);","F(out clonePreparationPending);","x.clonePreparationPending=false;"};foreach(var x in bad){bool caught=false;var r=CSharpSyntaxTree.ParseText("class X{void M(){"+x+"}}",opt).GetRoot();OK(!r.ContainsDiagnostics,"bad fixture");try{Scan(r,null,new int[3]);}catch(Exception){caught=true;}OK(caught,"missed: "+x);}
  summary="src="+files.Length+" fields 3->1; coreWrites pending/floor/slot=2/3/3; external writes/ref/out=0; pending readers=3; negatives=4";return members+"\nvoid ResetRun(){"+reset+"}";
 }
}
'@
$summary=''
$members=[W602Audit]::Project($src,[ref]$summary)
$head=@'
using System;
using System.Collections;
public class W602Projection {
 class PlayerController {internal Health healthHaver=new Health();internal IEnumerator effect;}
 class Health {internal bool IsVulnerable;}
 class GameManager {internal static GameManager Instance=new GameManager();internal PlayerController PrimaryPlayer=new PlayerController();}
 class GameUIRoot {internal static GameUIRoot Instance=new GameUIRoot();internal int calls;internal void ToggleUICamera(bool a){calls++;}}
 class Pixelator {internal static bool HasInstance=true;internal static Pixelator Instance=new Pixelator();internal void FadeToBlack(float a,bool b){}}
 class Entry {internal object Invoke(PlayerController p,object args){return p.effect;}}
 static Entry NativeCloneEffect=new Entry();enum LinkState{Connected} LinkState link=LinkState.Connected;bool IsClient,localDowned,localCloneWaiting;bool sessionStarted=true;uint sessionEpoch;byte teamCloneSlot;IEnumerator clonePreparationRoutine;
 void RestoreCoopPlayer(bool x){}
'@
$tail=@'
 class Effect:IEnumerator,IDisposable {internal bool throwDispose,once;public bool MoveNext(){if(once)return false;once=true;return true;}public object Current{get{return null;}}public void Reset(){}public void Dispose(){if(throwDispose)throw new ApplicationException();}}
 static void OK(bool b,string m){if(!b)throw new Exception(m);}
 bool State(bool pending,int floor,int slot){return clonePreparationPending==pending&&cloneFloorPreparation.HasPreparedFloor(floor)&&cloneFloorPreparation.OwnsCloneSlot(slot);}
 public static string Verify(){
  for(int i=0;i<4;i++){bool complete=(i&1)!=0,disposed=(i&2)!=0;var a=new W602Projection();var b=new W602Projection();
   OK(a.State(false,-1,0)&&b.State(false,-1,0),"defaults");
   a.teamCloneSlot=3;a.localCloneWaiting=true;GameManager.Instance.PrimaryPlayer.effect=new Effect{throwDispose=!disposed};
   var run=a.PrepareLocalClone(7,3);a.clonePreparationRoutine=run;OK(run.MoveNext()&&a.State(true,7,3)&&!a.localCloneWaiting&&b.State(false,-1,0),"entry/instance isolation");
   if(!complete)a.sessionEpoch++;int before=GameUIRoot.Instance.calls;bool threw=false;try{OK(!run.MoveNext(),"terminal");}catch(ApplicationException){threw=true;}
   bool keep=complete&&disposed;OK(threw==!disposed&&a.clonePreparationRoutine==null&&a.State(false,keep?7:-1,keep?3:0)&&a.teamCloneSlot==(keep?3:0)&&GameUIRoot.Instance.calls-before==(keep?0:1),"finally matrix "+i);
   a.cloneFloorPreparation.RecordSelection(10,2);a.cloneFloorPreparation.BeginPending();a.teamCloneSlot=2;a.localCloneWaiting=true;a.ResetRun();OK(a.State(false,-1,0)&&!a.localCloneWaiting&&a.teamCloneSlot==0&&b.State(false,-1,0),"run reset");
  }return "C#5 in-memory actual owner + PrepareLocalClone + reset slice: defaults, order, 4 completion/disposal combinations, full reset, two instances PASS";
 }
}
'@
Add-Type -CompilerOptions '/langversion:5','/nowarn:0414,0649' -TypeDefinition ($head+[Environment]::NewLine+$members+[Environment]::NewLine+$tail)
Write-Output $summary
Write-Output ([W602Projection]::Verify())
Write-Output 'PASS T3-P2-W6-02'
