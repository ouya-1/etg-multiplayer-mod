#requires -Version 7.0
# #2688: no game, disk assembly output or shared test runner.
$ErrorActionPreference='Stop'
$src=Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) src
$files=@(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs')
$libs=@('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object {Join-Path $PSHOME "$_.dll"})
foreach($lib in $libs){Add-Type -Path $lib}
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies ($libs+@('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W511Scan {
 public static int Owner, Views, Commands, GateReads;
 public static SyntaxNode Scan(string s, string file) {
 var tree=CSharpSyntaxTree.ParseText(s,new CSharpParseOptions(LanguageVersion.CSharp5));
 foreach(var diagnostic in tree.GetDiagnostics()) if(diagnostic.Severity==DiagnosticSeverity.Error) throw new Exception(file+": "+diagnostic);
 var root=tree.GetRoot();
 foreach(var n in root.DescendantNodes()){
 var v=n as VariableDeclaratorSyntax;
 if(v!=null && v.Parent.Parent is FieldDeclarationSyntax){
 string name=v.Identifier.ValueText;
 if(name=="foyerRushElevator"||name=="foyerRushFloor") throw new Exception("outside storage: "+name);
 if(name=="foyerRushPlatform"){
 if(Tokens(v.Parent.Parent)!="privatereadonlyFoyerRushPlatformCorefoyerRushPlatform=newFoyerRushPlatformCore();")throw new Exception("owner shape");Owner++;
 }}
 var p=n as PropertyDeclarationSyntax;
 if(p!=null && (p.Identifier.ValueText=="foyerRushElevator"||p.Identifier.ValueText=="foyerRushFloor")){
 var shape=p.Identifier.ValueText=="foyerRushElevator"?"privateShortcutElevatorControllerfoyerRushElevator{get{returnfoyerRushPlatform.Elevator;}}":"privateSpeculativeRigidbodyfoyerRushFloor{get{returnfoyerRushPlatform.Floor;}}";
 if(Tokens(p)!=shape)throw new Exception("writable or stale getter "+p); Views++;
 }
 var id=n as IdentifierNameSyntax;if(id==null)continue;
 var k=id.Identifier.ValueText; if(k!="foyerRushPlatform"&&k!="foyerRushFloor"&&k!="foyerRushElevator"&&k!="observedFloor"&&k!="observedElevator")continue;
 SyntaxNode x=id;
 var member=x.Parent as MemberAccessExpressionSyntax;
 if(member!=null && member.Name==x)x=member;
 while(x.Parent is ParenthesizedExpressionSyntax)x=x.Parent;
 if(k=="foyerRushPlatform"){
 var use=x.Parent as MemberAccessExpressionSyntax;
 if(use==null || use.Expression!=x)throw new Exception("owner escape: "+x);
 var m=use.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
 var a=use.Name.Identifier.ValueText;
 if(a=="Floor" || a=="Elevator"){
 if(!(use.Ancestors().OfType<PropertyDeclarationSyntax>().Any(z=>z.Identifier.ValueText==(a=="Floor"?"foyerRushFloor":"foyerRushElevator"))))throw new Exception("view access outside getter");
 }else{
 if(!(use.Parent is InvocationExpressionSyntax) || m==null ||
 !(a=="ObserveHostEntrance"&&m.Identifier.ValueText=="FoyerBossRushPrefix" ||
 a=="RestoreAfterReadyReset"&&m.Identifier.ValueText=="CommitLobbyChallengeStart" ||
 a=="ClearEntrance"&&m.Identifier.ValueText=="ResetFoyerRushEntry"))throw new Exception("unauthorized owner command: "+use);
 Commands++;
 }
 }
 if((k=="observedFloor"||k=="observedElevator") && id.Ancestors().OfType<ClassDeclarationSyntax>().First().Identifier.ValueText=="FoyerRushPlatformCore")continue;
 var ass=x.Parent as AssignmentExpressionSyntax;var arg=x.Parent as ArgumentSyntax;
 if((ass!=null&&ass.Left==x)||(arg!=null&&arg.RefKindKeyword.RawKind!=0)||x.Parent is PostfixUnaryExpressionSyntax||
 x.Parent.IsKind(SyntaxKind.PreIncrementExpression)||x.Parent.IsKind(SyntaxKind.PreDecrementExpression)||x.Parent.IsKind(SyntaxKind.AddressOfExpression)||x.Parent is RefExpressionSyntax)throw new Exception("outside write/ref: "+x);
 if(file=="EtgMultiplayerFoyerGate.cs" && k=="foyerRushFloor")GateReads++;
 }
 return root;}
 public static string Tokens(SyntaxNode n){return String.Concat(n.DescendantTokens().Select(t=>t.Text));}
 public static MemberDeclarationSyntax Get(SyntaxNode r,string name){return r.DescendantNodes().OfType<MemberDeclarationSyntax>().Single(n=>{
 var c=n as ClassDeclarationSyntax;if(c!=null)return c.Identifier.ValueText==name;
 var m=n as MethodDeclarationSyntax;if(m!=null)return m.Identifier.ValueText==name;
 var p=n as PropertyDeclarationSyntax;if(p!=null)return p.Identifier.ValueText==name;
 var f=n as FieldDeclarationSyntax;return f!=null && f.Declaration.Variables.Any(v=>v.Identifier.ValueText==name);});}
 public static string Rejection(SyntaxNode r){
 var f=Get(r,"CommitLobbyChallengeStart").DescendantNodes().OfType<FinallyClauseSyntax>().Single();
 var branch=(IfStatementSyntax)f.Block.Statements[0];
 if(Tokens(branch.Condition)!="!sessionStarted")throw new Exception("rejection guard");
 var ss=((BlockSyntax)branch.Statement).Statements;
 int i=Enumerable.Range(0,ss.Count).Single(j=>Tokens(ss[j])=="ShortcutElevatorControllerelevator=foyerRushFrozen?foyerRushElevator:null;");
 var body=ss.Skip(i).Take(5).ToArray();
 if(String.Concat(body.Select(Tokens))!="ShortcutElevatorControllerelevator=foyerRushFrozen?foyerRushElevator:null;SpeculativeRigidbodyplatform=foyerRushFrozen?foyerRushFloor:null;CancelLobbyStart();ResetLobbyReadiness();foyerRushPlatform.RestoreAfterReadyReset(elevator,platform);")throw new Exception("rejection order");
 return String.Join("\n",body.Select(x=>x.ToString()));}
}
'@
foreach($f in $files){
 $r=[W511Scan]::Scan([IO.File]::ReadAllText($f.FullName),$f.Name)
 if($f.Name -ceq 'EtgMultiplayerFoyerBossRush.cs'){$boss=$r}
 if($f.Name -ceq 'EtgMultiplayerFoyerLobby.cs'){$lobby=$r}
}
if([W511Scan]::Owner -ne 1 -or [W511Scan]::Views -ne 2 -or [W511Scan]::Commands -ne 3 -or [W511Scan]::GateReads -ne 2){throw 'incomplete owner/call/reader inventory'}
$neg=0
foreach($bad in 'p.foyerRushElevator=null;','M(out this.foyerRushFloor);','M(ref p.foyerRushElevator);'){
 try{$null=[W511Scan]::Scan("class Bad{void F(){$bad}}",'negative')}
 catch{if($_.Exception.ToString() -notmatch 'outside write/ref:'){throw};$neg++}
}
if($neg -ne 3){throw 'negative accepted'}
function Member($n){[W511Scan]::Get($boss,$n)}
$core=Member 'FoyerRushPlatformCore'
$shape=[W511Scan]::Tokens($core)
if($core.Members.Count -ne 7 -or !$shape.StartsWith('privatesealedclassFoyerRushPlatformCore{privateShortcutElevatorControllerobservedElevator;privateSpeculativeRigidbodyobservedFloor;') -or [regex]::Matches($shape,'\{observedElevator=elevator;observedFloor=floor;\}').Count -ne 2 -or !$shape.Contains('{observedElevator=null;observedFloor=null;}')){throw 'core defaults/order/surface'}
$reset=[W511Scan]::Tokens((Member 'ResetFoyerRushEntry'))
if(!$reset.Contains('{foyerRushFrozen=false;foyerRushSelection=null;foyerRushPlatform.ClearEntrance();foyerBossRushDisplayState.foyerShortcutController=null;')){throw 'reset order'}
$real=@('FoyerRushPlatformCore','foyerRushPlatform','foyerRushElevator','foyerRushFloor','FoyerBossRushDisplayState','foyerBossRushDisplayState','FoyerBossRushPrefix','ResetFoyerRushEntry','HandleFoyerShortcutPlatePress') | ForEach-Object {(Member $_).ToString()}
$reject=[W511Scan]::Rejection($lobby)
$model=@'
using System;
public class PlayerController {}
public class ShortcutElevatorController {}
public class SpeculativeRigidbody { public PlayerController player; public T GetComponent<T>() where T:class {return player as T;} }
public class GameManager {public static GameManager Instance=new GameManager(); public static bool HasInstance=true;public bool IsFoyer=true;public PlayerController PrimaryPlayer=new PlayerController();}
public class EtgMultiplayerPlugin{
 static EtgMultiplayerPlugin Instance;
 bool IsClient,hosting,sessionStarted,foyerRushFrozen;
 byte lobbyStage,lobbyLoadMembers; int? foyerRushSelection;
 byte FoyerRushAssemblyMask(){return 3;}
 int requests,phase;void SendFoyerShortcutRotateRequest(bool right){requests++;}
 void TryHostRotateShortcut(ShortcutElevatorController e,bool r){}
 void CancelLobbyStart(){Check(phase++==0);ResetFoyerRushEntry();}
 void ResetLobbyReadiness(){Check(phase++==1 && !foyerRushFrozen && foyerRushElevator==null && foyerRushFloor==null);ResetFoyerRushEntry();}
 static void Check(bool b){if(!b)throw new Exception("runtime assertion");}
'@ + ($real -join [Environment]::NewLine) + " void Reject(){ $reject } " + @'
 public static void Run(){
 var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();Instance=a;a.hosting=true;
 var e=new ShortcutElevatorController();var alt=new ShortcutElevatorController();
 var f=new SpeculativeRigidbody();var other=new SpeculativeRigidbody();var p=new SpeculativeRigidbody{player=GameManager.Instance.PrimaryPlayer};
 Check(a.foyerRushElevator==null&&a.foyerRushFloor==null&&b.foyerRushElevator==null&&b.foyerRushFloor==null);
 Check(!FoyerBossRushPrefix(e,other,f)&&a.foyerRushElevator==null);
 Check(!FoyerBossRushPrefix(e,p,f)&&a.foyerRushElevator==e&&a.foyerRushFloor==f&&b.foyerRushFloor==null);
 a.lobbyStage=1;Check(!FoyerBossRushPrefix(alt,p,other)&&a.foyerRushElevator==e&&a.foyerRushFloor==f);
 a.IsClient=true; a.lobbyStage=0; Check(!FoyerBossRushPrefix(alt,p,other)&&!HandleFoyerShortcutPlatePress(alt,true)&&a.requests==1);
 Check(a.foyerRushElevator==e&&a.foyerRushFloor==f&&a.foyerBossRushDisplayState.foyerShortcutController==alt);a.IsClient=false;
 a.sessionStarted=true;a.foyerRushFrozen=true;a.lobbyLoadMembers=3;
 Check(!FoyerBossRushPrefix(alt,p,other)&&FoyerBossRushPrefix(e,p,f));a.sessionStarted=false;
 a.foyerRushSelection=5;a.Reject();Check(a.phase==2 && a.foyerRushElevator==e&&a.foyerRushFloor==f&&!a.foyerRushFrozen&&!a.foyerRushSelection.HasValue&&a.foyerBossRushDisplayState.foyerShortcutController==null);
 a.phase=0;a.Reject();Check(a.foyerRushElevator==null&&a.foyerRushFloor==null&&b.foyerRushElevator==null);
 }
}
'@
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0414'
[EtgMultiplayerPlugin]::Run()
"PASS #2688 C#5 sources=$($files.Count) owner=1 getterOnly=2 outsideWrites=0 refOut=0 commandSites=3 FoyerGateReads=2 negatives=$neg; native prefix, client rotation, frozen/unfrozen rejection, ordered reset, instance isolation."
