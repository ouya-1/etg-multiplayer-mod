# W12-05: parse all production sources; project the real clock, field and both complete draw methods.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src=Join-Path $root 'src'
$names='src/Gameplay/ItemsAndOther/UI/EtgMultiplayerNames.cs'
$guard='src/Gameplay/ItemsAndOther/UI/EtgMultiplayerBackgroundInputGuard.cs'
$wait='src/Session/EtgMultiplayerReconnectWait.cs'
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Check([bool]$ok,[string]$msg){if(-not $ok){throw $msg}}
function Flat($node){$node.ToString() -replace '\s',''}
$shadow='src/Presentation/EtgMultiplayerShadowPlayer.cs'
$stateShape='privatereadonlyPlayerNamePresentation.StatenamePresentation=newPlayerNamePresentation.State();'
$ownerShape='internalreadonlyNoticeClickBlockClockCoreNoticeClock=newNoticeClickBlockClockCore();'
$getterShape='privatePlayerNamePresentation.NoticeClickBlockClockCorenoticeClickBlockClock{get{returnnamePresentation.NoticeClock;}}'
$drawShape='privatevoidDrawNotices(){PlayerNamePresentation.DrawNotices(newPlayerNamePort(this),noticeClickBlockClock);}'
$clockParam='NoticeClickBlockClockCorenoticeClickBlockClock'
$viol=[Collections.Generic.List[string]]::new()
$counts=@{raw=0;rawUse=0;states=0;stateType=0;owners=0;cores=0;ownerType=0;ownerRead=0;getter=0;getterType=0;param=0;paramType=0;forwarded=0;reads=0;arms=0;external=0;byref=0}
$found=@{}
function Ancestor($node,[string]$kind){
 for($p=$node.Parent;$p;$p=$p.Parent){if($p.GetType().Name -ceq $kind){return $p}}
}
function ProjectNamePort($port){
 # Project the actual adapters used by the notice path; do not pull in unrelated rescue/Unity members.
 $needed='owner','PlayerNamePort','MaxGuestSlots','IsClient','Hosting','SessionStarted','LocalSlot','SettlementVisible','Name','Text','Scale','Leave','IsReserved','TryHostPeerAge','TryRemotePeerAge'
 $slice=[Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::StructDeclaration('PlayerNamePort').Members
 $seen=@{}
 foreach($m in $port.Members){
   $key=if($m.GetType().Name -ceq 'FieldDeclarationSyntax'){$m.Declaration.Variables[0].Identifier.ValueText}else{$m.Identifier.ValueText}
   if($key -cnotin $needed){continue}
   Check (!$seen.ContainsKey($key)) "duplicate name port member: $key"
   if($key -ceq 'Leave'){Check ((Flat $m) -ceq 'internalvoidLeave(){owner.LeaveMultiplayerToMainMenu();}') 'notice leave port must immediately forward'}
   $seen[$key]=$true; $slice=$slice.Add($m)
 }
 Check ($seen.Count -eq $needed.Count) 'incomplete production name port'
 $port.WithMembers($slice).ToFullString()
}
function Audit([string]$path,[string]$source) {
 $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$opt)
 foreach($d in $tree.GetDiagnostics()){if($d.Severity -eq 'Error'){throw "$path | $d"}}
 # Ordinary and Unicode-escaped spellings: Roslyn Identifier.ValueText below is authoritative.
 if($path -cne $wait -and $source -cnotmatch 'noticeClickBlock|NoticeClickBlockClock|NoticeClock|namePresentation|PlayerNamePresentation|\\[uU]'){return}
 foreach($n in $tree.GetRoot().DescendantNodes()){
   $kind=$n.GetType().Name; $id=$n.Identifier.ValueText
   if($kind -eq 'UsingDirectiveSyntax' -and $path -ceq $names -and $n.Alias.Name.Identifier.ValueText -ceq 'NamePort'){
     Check ((Flat $n) -ceq 'usingNamePort=EtgMultiplayerPlugin.PlayerNamePort;') 'name port alias'
     $found.alias=$n.ToFullString();continue
   }
   if($kind -eq 'StructDeclarationSyntax' -and $path -ceq $shadow -and $id -ceq 'PlayerNamePort' -and $n.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'){
     $found.port=ProjectNamePort $n;continue
   }
   if($kind -eq 'ClassDeclarationSyntax' -and $path -ceq $names){
     if($id -ceq 'PlayerNamePresentation'){
       Check ($n.Parent.GetType().Name -ceq 'NamespaceDeclarationSyntax' -and $n.Parent.Name.ToString() -ceq 'EtgMultiplayer' -and (Flat $n.Modifiers) -ceq 'internalstatic') 'notice domain location'
     }
     if($id -ceq 'State' -and $n.Parent.Identifier.ValueText -ceq 'PlayerNamePresentation'){
       Check ((Flat $n.Modifiers) -ceq 'internalsealed') 'notice state shape'
       $found.state=$n.ToFullString();continue
     }
   }
   if($kind -eq 'MethodDeclarationSyntax'){
     if($path -ceq $names -and $n.Parent.Identifier.ValueText -ceq 'PlayerNamePresentation' -and $id -cin 'DrawNotices','SessionOverlayAllowed','BuildDisconnectBanner','WaitingForReconnect'){
       if($id -ceq 'DrawNotices'){Check ((Flat $n.Modifiers) -ceq 'internalstatic' -and (Flat $n.ParameterList) -ceq ('(NamePortport,'+$clockParam+')')) 'notice draw signature'}
       $found[$id]=$n.ToFullString()
     }
     if($path -ceq $shadow -and $id -ceq 'DrawNotices' -and $n.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'){
       Check ((Flat $n) -ceq $drawShape) 'notice bridge must pass its own port and clock'
       $found.drawBridge=$n.ToFullString()
     }
     if($path -ceq $wait -and $id -ceq 'Draw' -and $n.Parent.Identifier.ValueText -ceq 'ReconnectWait'){$found.forward=$n.ToFullString()}
     if($path -ceq $guard -and $id -ceq 'DrawWaitOverlay' -and $n.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $n.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'ReconnectWait.IHost'){$found.reconnect=$n.ToFullString()}
     continue
   }
   if($kind -eq 'VariableDeclaratorSyntax' -and $id -ceq 'DisconnectBannerGrace' -and $path -ceq $names -and $n.Parent.Parent.Parent.Identifier.ValueText -ceq 'PlayerNamePresentation'){
     $found.grace=$n.Parent.Parent.ToFullString();continue
   }
   if($kind -eq 'VariableDeclaratorSyntax' -and $id -ceq 'namePresentation'){
     $counts.states++
     if($path -cne $shadow -or $n.Parent.Parent.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or (Flat $n.Parent.Parent) -cne $stateShape){$viol.Add("unexpected presentation state owner: $path")}
     $found.stateOwner=$n.Parent.Parent.ToFullString();continue
   }
   if($kind -eq 'IdentifierNameSyntax' -and $id -ceq 'State' -and $n.Parent.GetType().Name -ceq 'QualifiedNameSyntax' -and (Flat $n.Parent) -cmatch '(^|[.:])PlayerNamePresentation\.State$'){
     $field=Ancestor $n 'FieldDeclarationSyntax'; $counts.stateType++
     if($path -cne $shadow -or !$field -or (Flat $field) -cne $stateShape){$viol.Add("second presentation state or escape: $path")}
     continue
   }
   if($kind -eq 'ObjectCreationExpressionSyntax' -and $path -ceq $names -and (Flat $n.Type) -ceq 'State'){$viol.Add("second presentation state: $path");continue}
   if($kind -notin 'VariableDeclaratorSyntax','ClassDeclarationSyntax','IdentifierNameSyntax','ParameterSyntax','PropertyDeclarationSyntax' -or $id -cnotin 'noticeClickBlockUntil','noticeClickBlockClock','NoticeClickBlockClockCore','NoticeClock'){continue}
   if($kind -eq 'ClassDeclarationSyntax' -and $id -ceq 'NoticeClickBlockClockCore'){
     $counts.cores++
     if($path -cne $names -or $n.Parent.Identifier.ValueText -cne 'PlayerNamePresentation' -or (Flat $n.Modifiers) -cne 'internalsealed' -or $n.Members.Count -ne 3){
       $viol.Add("unexpected core shape/location: $path")
     }
     $found.core=$n.ToFullString()
     continue
   }
   if($kind -eq 'VariableDeclaratorSyntax' -and $id -ceq 'NoticeClock'){
     $counts.owners++;$cls=$n.Parent.Parent.Parent
     if($path -cne $names -or $cls.Identifier.ValueText -cne 'State' -or $cls.Parent.Identifier.ValueText -cne 'PlayerNamePresentation' -or (Flat $n.Parent.Parent) -cne $ownerShape){
       $viol.Add("clock must be one initialized readonly instance in presentation state: $path")
     }
     continue
   }
   if($kind -eq 'PropertyDeclarationSyntax' -and $id -ceq 'noticeClickBlockClock'){
     $counts.getter++
     if($path -cne $shadow -or $n.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or (Flat $n) -cne $getterShape){$viol.Add("unexpected clock getter: $path")}
     $found.getter=$n.ToFullString();continue
   }
   if($kind -eq 'ParameterSyntax' -and $id -ceq 'noticeClickBlockClock'){
     $counts.param++;$method=$n.Parent.Parent
     if($path -cne $names -or $method.Identifier.ValueText -cne 'DrawNotices' -or $method.Parent.Identifier.ValueText -cne 'PlayerNamePresentation' -or (Flat $n) -cne $clockParam){$viol.Add("unexpected clock parameter: $path")}
     continue
   }
   if($kind -eq 'VariableDeclaratorSyntax' -and $id -ceq 'noticeClickBlockUntil'){
     $counts.raw++
     if($path -cne $names -or $n.Parent.Parent.Parent.Identifier.ValueText -cne 'NoticeClickBlockClockCore' -or (Flat $n.Parent.Parent) -cne 'privatefloatnoticeClickBlockUntil;'){$viol.Add("deadline must be private, zero-initialized float in core: $path")}
     continue
   }
   if($kind -ne 'IdentifierNameSyntax'){$viol.Add("unexpected $kind $id at $path");continue}
   if($id -ceq 'NoticeClickBlockClockCore'){
     $field=Ancestor $n 'FieldDeclarationSyntax'; $getter=Ancestor $n 'PropertyDeclarationSyntax'
     if($path -ceq $names -and $field -and (Flat $field) -ceq $ownerShape){$counts.ownerType++}
     elseif($path -ceq $shadow -and $getter -and (Flat $getter) -ceq $getterShape){$counts.getterType++}
     elseif($path -ceq $names -and $n.Parent.GetType().Name -ceq 'ParameterSyntax' -and (Flat $n.Parent) -ceq $clockParam){$counts.paramType++}
     else{$viol.Add("second owner or core escape: $path")}
     continue
   }
   if($id -ceq 'NoticeClock'){
     $getter=Ancestor $n 'PropertyDeclarationSyntax'; $counts.ownerRead++
     if($path -cne $shadow -or !$getter -or (Flat $getter) -cne $getterShape){$viol.Add("clock field may only back the plugin getter: $path")}
     continue
   }
   $meth=$null; $cls=$null; $isRef=$false
   for($p=$n.Parent;$null -ne $p;$p=$p.Parent){
     $pk=$p.GetType().Name
     if($pk -ceq 'ArgumentSyntax' -and $p.RefOrOutKeyword.ValueText -in 'ref','out'){$isRef=$true}
     if($pk -ceq 'MethodDeclarationSyntax' -and !$meth){$meth=$p}
     if($pk -ceq 'ClassDeclarationSyntax'){$cls=$p;break}
   }
   if($isRef){$counts.byref++;$viol.Add("ref/out $id at $path")}
   if($id -ceq 'noticeClickBlockUntil'){
     $counts.rawUse++
     if($path -cne $names -or $cls.Identifier.ValueText -cne 'NoticeClickBlockClockCore'){
       $counts.external++;$viol.Add("external raw deadline use: $path")
     } elseif(!(($meth.Identifier.ValueText -ceq 'IsBlocked' -and (Flat $meth.Body) -ceq '{returnnow<noticeClickBlockUntil;}') -or ($meth.Identifier.ValueText -ceq 'BlockAfterExitClick' -and (Flat $meth.Body) -ceq '{noticeClickBlockUntil=now+1f;}'))){$viol.Add('non-canonical core operation')}
     continue
   }
   if($path -ceq $shadow -and $meth -and (Flat $meth) -ceq $drawShape -and $cls.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'){$counts.forwarded++;continue}
   $site=($path -ceq $names -and $meth.Identifier.ValueText -ceq 'DrawNotices' -and $cls.Identifier.ValueText -ceq 'PlayerNamePresentation')
   $nested=($path -ceq $guard -and $meth.Identifier.ValueText -ceq 'DrawWaitOverlay' -and $cls.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $meth.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'ReconnectWait.IHost')
   $call=$n.Parent.Parent
   if((!$site -and !$nested) -or $call.GetType().Name -ne 'InvocationExpressionSyntax'){$viol.Add("unexpected owner access: $path");continue}
   $callText=Flat $call
   if($callText -ceq 'noticeClickBlockClock.IsBlocked(Time.unscaledTime)'){
     $counts.reads++
   } elseif($callText -ceq 'noticeClickBlockClock.BlockAfterExitClick(Time.unscaledTime)'){
     $counts.arms++
     $block=$call.Parent.Parent
     $leave=if($site){'port.Leave();'}else{'LeaveMultiplayerToMainMenu();'}
     if($block.GetType().Name -ne 'BlockSyntax' -or $block.Statements.Count -ne 2 -or (Flat $block.Statements[0]) -cne ($callText+';') -or (Flat $block.Statements[1]) -cne $leave){
       $viol.Add("arm must immediately precede leave: $path")
     }
   } else {$viol.Add("owner alias, reassignment, mutation, or escape: $path")}
 }
}
$num=0
$dirs=[Collections.Generic.Stack[string]]::new()
Check (([IO.File]::GetAttributes($src) -band [IO.FileAttributes]::ReparsePoint) -eq 0) 'linked src'
$dirs.Push($src)
while($dirs.Count){
 foreach($f in [IO.Directory]::EnumerateFileSystemEntries($dirs.Pop())){
  $attr=[IO.File]::GetAttributes($f)
  Check (($attr -band [IO.FileAttributes]::ReparsePoint) -eq 0) "linked source: $f"
  if($attr -band [IO.FileAttributes]::Directory){$dirs.Push($f);continue}
  if([IO.Path]::GetExtension($f) -ine '.cs'){continue}
  Audit ([IO.Path]::GetRelativePath($root,$f).Replace('\','/')) ([IO.File]::ReadAllText($f))
  $num++
 }
}
Check (!$viol.Count) ("all-src ownership failure: "+($viol -join '; '))
Check ($counts.raw -eq 1 -and $counts.rawUse -eq 2 -and $counts.cores -eq 1 -and $counts.owners -eq 1 -and $counts.ownerType -eq 2 -and $counts.reads -eq 2 -and $counts.arms -eq 2) ('wrong ownership/call counts: '+($counts|ConvertTo-Json -Compress))
Check ($counts.states -eq 1 -and $counts.stateType -eq 2 -and $counts.ownerRead -eq 1 -and $counts.getter -eq 1 -and $counts.getterType -eq 1 -and $counts.param -eq 1 -and $counts.paramType -eq 1 -and $counts.forwarded -eq 1) ('wrong state/getter/forward counts: '+($counts|ConvertTo-Json -Compress))
foreach($k in 'alias','port','core','state','stateOwner','getter','DrawNotices','drawBridge','SessionOverlayAllowed','WaitingForReconnect','BuildDisconnectBanner','grace','reconnect','forward'){Check ($null -ne $found[$k]) "missing production member: $k"}
"Roslyn C#5 src=$num core=1 owner=1 deadline=1 guards=2 exitArms=2 outsideRawAccess=0 outsideRawWrites=0 refOut=0 ownerEscapes=0"
# Each mutant must actually be seen by the same production scanner.
$cases=@('noticeClickBlockClock.noticeClickBlockUntil=9f;', 'Touch(ref noticeClickBlockClock.noticeClickBlockUntil);','Touch(out noticeClickBlockClock.noticeClickBlockUntil);','object alias=noticeClickBlockClock;',
         'object alias=state.NoticeClock;', 'var second=new PlayerNamePresentation.State();')
foreach($case in $cases){
 $prior=$viol.Count; $raw=$counts.external; $ref=$counts.byref
 Audit '__negative__.cs' ('partial class EtgMultiplayerPlugin { void Bad(){'+$case+'} }')
 Check ($viol.Count -gt $prior) "negative escaped: $case"
 if($case.Contains('Until')){Check ($counts.external -gt $raw) 'raw negative missed'}
 if($case.Contains('Touch')){Check ($counts.byref -gt $ref) 'ref/out negative missed'}
}
"negative controls=$($cases.Count) (direct write/ref/out/owner escape/state clock escape/second state)"
# Production owner, domain draws, and the port/getter/forwarders are Roslyn projections; external gameplay/UI inputs are doubles.
$projection=@'
using System;
using System.Collections.Generic;
using System.Text;
namespace W1205 {
'@ + $found.alias + @'
class Time { public static float Now; public static int Reads; public static float unscaledTime { get { Reads++;return Now; } } }
class GameManager { public static GameManager Instance=new GameManager(); public bool IsPaused,IsLoadingLevel=false; }
class Screen {public const int width=1920,height=1080;}
class Mathf {public static float Min(float a,float b){return Math.Min(a,b);}public static int Max(int a,int b){return Math.Max(a,b);}public static int RoundToInt(float v){return (int)Math.Round(v);} }
struct Rect {public float x,yMax;public Rect(float a,float b,float w,float h){x=a;yMax=b+h;}}
class UiSkin {
 public static string Click="";public static float ClickTime;public static int Banners;
 public static Rect BannerRect(float x,float y,float w,float h){return new Rect(x,y,w,h);}
 public static void DrawBanner(Rect b,string s,int f){Banners++;}
 public static bool DrawButton(Rect b,string s,int f){if(Click!=s)return false;Time.Now=ClickTime;return true;}
}
class PlayerOutlines {}
internal static class PlayerNamePresentation {
'@ + $found.core + $found.state + $found.grace + $found.SessionOverlayAllowed + $found.WaitingForReconnect + $found.BuildDisconnectBanner + $found.DrawNotices + @'
}
class ReconnectWait {
 public interface IHost {bool DrawWaitOverlay(ReconnectWait wait);}
 public byte Slot=1;
 public void PauseFor(IHost host,object target,byte slot,int generation){Slot=slot;} public void Clear(IHost host){Slot=0;}
'@ + $found.forward + @'
}
public class EtgMultiplayerPlugin : ReconnectWait.IHost {
'@ + $found.stateOwner + $found.getter + $found.port + $found.drawBridge + @'
 class Peer {public int assignedSlot,handle;public float lastRx=0f;}
 private Dictionary<int,Peer> participants=new Dictionary<int,Peer>(),peers=new Dictionary<int,Peer>(),remotePlayers=new Dictionary<int,Peer>();
 const int MaxPeers=3;static readonly string[] slotLabels={"1","2","3","4"};
 bool IsClient,hosting=true,sessionStarted=true,show=true,menu,ready=true;
 int mySlot,currentFloorDescriptor=1,leaves,broadcasts;bool throwOnLeave;
 bool settlementVisible {get{return !show;}}
 bool ParticipantSlotReserved(int slot){return slot==1;}
 float HudScale(){return 1f;}
 static string MenuText(string english,string chinese){return english;}
 string DisplayName(int s){return "seat";}
 int ParticipantForSlot(int i){return i;}
 bool IsBlockingOverlayUiOpen(){return menu;}
 static bool NativeFloorReady(int floor){return floor>0;}
 void BroadcastRoster(){broadcasts++;}
 void LeaveMultiplayerToMainMenu(){
   leaves++;
   if(!noticeClickBlockClock.IsBlocked(Time.Now))throw new Exception("leave ran before arm");
   if(throwOnLeave)throw new InvalidOperationException("test leave");
 }
 int ActiveReconnectWaitFloor(){return ready?1:0;}
'@ + $found.reconnect + @'
 static int samples;
 static void Assert(bool ok,string s){samples++;if(!ok)throw new Exception("projection: "+s);}
 static void Frame(float guard,string button,float click){
   Time.Now=guard;Time.Reads=0;UiSkin.Banners=0;UiSkin.Click=button;UiSkin.ClickTime=click;
 }
 public static int Verify(){
   EtgMultiplayerPlugin a=new EtgMultiplayerPlugin(),b=new EtgMultiplayerPlugin();
   ReconnectWait r=new ReconnectWait();a.participants.Add(1,new Peer{assignedSlot=1,handle=2});
   Assert(!Object.ReferenceEquals(a.noticeClickBlockClock,b.noticeClickBlockClock),"separate owners");
   Assert(a.noticeClickBlockClock.IsBlocked(-float.Epsilon)&&!a.noticeClickBlockClock.IsBlocked(0f)&&!b.noticeClickBlockClock.IsBlocked(0f),"zero defaults, strict compare");
   a.show=false;Frame(0,"",0);a.DrawNotices();Assert(Time.Reads==0&&UiSkin.Banners==0,"notice availability first");a.show=true;
   a.menu=true;Frame(0,"",0);Assert(!r.Draw(a)&&Time.Reads==0,"reconnect menu first");a.menu=false;
   a.ready=false;Frame(0,"",0);Assert(!r.Draw(a)&&Time.Reads==0,"generation first");a.ready=true;
   GameManager.Instance.IsPaused=true;Frame(1,"Leave Session",99);a.DrawNotices();Assert(a.leaves==0&&Time.Reads==1&&UiSkin.Banners==1,"paused no exit");GameManager.Instance.IsPaused=false;
   Frame(2,"Leave Session",4);a.DrawNotices();
   Assert(a.leaves==1&&Time.Reads==2,"disconnect uses fresh unscaled sample on click");
   Frame(4.999f,"Leave Session",8);Assert(!r.Draw(a)&&a.leaves==1&&UiSkin.Banners==0,"disconnect blocks reconnect");
   Frame(4.999f,"",0);b.DrawNotices();Assert(UiSkin.Banners==1,"other instance unaffected");
   Frame(5,"Continue now",5.1f);Assert(r.Draw(a)&&r.Slot==0&&a.broadcasts==1&&Time.Reads==1&&a.leaves==1,"equal deadline admits continue without arm");
   Frame(5.1f,"",0);a.DrawNotices();Assert(UiSkin.Banners==1,"continue does not arm");
   Frame(5.1f,"Leave Session",8);a.throwOnLeave=true;bool threw=false;
   try{r.Draw(a);}catch(InvalidOperationException e){threw=e.Message=="test leave";}finally{a.throwOnLeave=false;}
   Assert(threw&&a.leaves==2&&Time.Reads==2,"reconnect arm precedes throwing leave");
   Frame(8.999f,"Leave Session",99);a.DrawNotices();Assert(a.leaves==2&&UiSkin.Banners==0&&Time.Reads==1,"reconnect blocks disconnect after exception");
   Frame(9,"",0);a.DrawNotices();Assert(UiSkin.Banners==1,"strict boundary");
   Frame(10,"Pause for 2 · seat",11);Assert(r.Draw(a)&&r.Slot==1&&Time.Reads==1,"pause no arm");
   Frame(10,"Continue now",11);Assert(r.Draw(a)&&r.Slot==0&&Time.Reads==1,"unarmed continue");
   Assert(a.noticeClickBlockClock.IsBlocked(8.99f)&&!a.noticeClickBlockClock.IsBlocked(9f),"continue/pause do not reset earlier deadline");
   a.IsClient=true;b.mySlot=1;
   Assert(!a.noticeClickBlockClock.IsBlocked(float.NaN),"raw less-than NaN behavior");
   return samples;
 }
}}
'@
# Add-Type emits the C#5 projection in memory; no game, native installs, or output assembly.
Add-Type -TypeDefinition $projection -CompilerOptions '/langversion:5','/warn:0'
$samples=[W1205.EtgMultiplayerPlugin]::Verify()
"PASS W12-05: projected real core and two draw paths; runtime assertions=$samples"
