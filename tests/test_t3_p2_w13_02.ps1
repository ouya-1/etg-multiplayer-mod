#requires -Version 7
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$g=Join-Path $root 'src\Gameplay\ItemsAndOther\Coop\EtgMultiplayerGhostShots.cs'
$l=Join-Path $root 'src\Session\EtgMultiplayerLifecycle.cs'
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Assert($ok,$message) {if(!$ok){throw $message}}
function Parse($s,$p) {
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opt,$p)
    foreach($d in $tree.GetDiagnostics()){if($d.Severity -eq 'Error'){throw "$p $d"}}
    return $tree.GetRoot()
}
function Named($a,$kind,$name) {
    $nodes=@($a.DescendantNodes()|Where-Object {$_.GetType().Name -ceq $kind -and $_.Identifier.ValueText -ceq $name})
    Assert ($nodes.Count -eq 1) "Expected exactly one $kind $name"
    return $nodes[0]
}
function Tokens($node){return (($node.DescendantTokens()|ForEach-Object Text) -join ' ')}
function Digest($s){return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($s)))}
function Check-Sites($ast,$path,$counts) {
    foreach($t in $ast.DescendantTokens()){
        if($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken){continue}
        $k=$t.ValueText
        if($k -cnotin 'receivedGhostShotSequence','ghostShotReceiveSequence','GhostShotReceiveSequenceCore'){continue}
        $n=$t.Parent; $a=$n;$method='';$class=''
        while($null -ne $a){
            if($a -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]){$method=$a.Identifier.ValueText}
            if($a -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]){$class=$a.Identifier.ValueText;break}
            $a=$a.Parent
        }
        if($k -ceq 'receivedGhostShotSequence'){
            Assert ($class -ceq 'GhostShotReceiveSequenceCore' -and $path -eq $g) "outside raw access: $path $method"
            $counts.raw++;continue
        }
        if($k -ceq 'GhostShotReceiveSequenceCore'){
            Assert ($path -eq $g) "outside type: $path";$counts.types++;continue
        }
        if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]){
            Assert ($class -ceq 'EtgMultiplayerPlugin' -and $path -eq $g -and (Tokens $n.Parent.Parent) -ceq 'private readonly GhostShotReceiveSequenceCore ghostShotReceiveSequence = new GhostShotReceiveSequenceCore ( ) ;') 'owner declaration'
            $counts.fields++;continue
        }
        $m=$n.Parent
        Assert ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $m.Expression -eq $n -and $class -ceq 'EtgMultiplayerPlugin') "owner escape: $method"
        $op=$m.Name.Identifier.ValueText
        $key="$method/$op"
        $allowed=@{'HandleGhostShotState/TryReceiveState'=$g;'HandleGhostShotEnd/ObserveEnd'=$g;'HandleGhostShotEnd/Current'=$g;'EndGhostShot/Current'=$g;'ClearGhostShots/Current'=$g;'ResetCoopSession/ResetForNewRun'=$l}
        Assert ($allowed[$key] -eq $path) "outside owner site: $key"
        if($op -ceq 'Current'){
            $context=Tokens $m.Parent
            Assert ($context -cin @('terminal . SampleSequence == ghostShotReceiveSequence . Current','ghostShotState . clientEndedGhostShotSeq [ shot . frame . Id ] = ghostShotReceiveSequence . Current','ghostShotState . clientSlotClearedSeq [ slot ] = ghostShotReceiveSequence . Current')) 'illegal Current access'
        } else {Assert ($m.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) 'command captured'}
        Assert (!$counts.ContainsKey($key)) "duplicate $key";$counts[$key]=1;$counts.sites++
    }
}
$counts=@{raw=0;fields=0;types=0;sites=0}
$trees=@{}
$src=Join-Path $root 'src'
$files=@(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach($f in $files){
    $s=[IO.File]::ReadAllText($f.FullName);$ast=Parse $s $f.FullName
    if($s -cmatch 'receivedGhostShotSequence|ghostShotReceiveSequence|GhostShotReceiveSequenceCore|\\[uU][0-9A-Fa-f]'){Check-Sites $ast $f.FullName $counts}
    if($f.FullName -in $g,$l -or $f.Name -in 'EtgMultiplayerProtocol.cs','EtgMultiplayerGhostShotWire.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerPacketSlice.cs'){$trees[$f.Name]=$ast}
}
Assert ($counts.fields -eq 1 -and $counts.sites -eq 6 -and $counts.types -eq 3 -and $counts.raw -eq 9) "inventory $($counts | Out-String)"
$neg=0
foreach($bad in 'receivedGhostShotSequence = 3;','M(out receivedGhostShotSequence);','M(ref receivedGhostShotSequence);','Hold(ghostShotReceiveSequence);','ghostShotReceiveSequence.Current = 2;','M(out ghostShotReceiveSequence.Current);','M(ref ghostShotReceiveSequence.Current);'){
    $rejected=$false
    try {Check-Sites (Parse "partial class EtgMultiplayerPlugin { void EndGhostShot(){ $bad } }" $g) $g @{}}
    catch {if($_.Exception.Message -notmatch '^outside raw access|^owner escape|^illegal Current access'){throw};$rejected=$true}
    Assert $rejected "negative accepted: $bad";$neg++
}
$GTree=$trees['EtgMultiplayerGhostShots.cs'];$LTree=$trees['EtgMultiplayerLifecycle.cs']
$class='ClassDeclarationSyntax';$meth='MethodDeclarationSyntax';$var='VariableDeclaratorSyntax'
$core=Named $GTree $class 'GhostShotReceiveSequenceCore'
Assert ($core.Modifiers.ToString() -ceq 'private sealed' -and $core.Members.Count -eq 5 -and (Tokens $core.Members[0]) -ceq 'private uint receivedGhostShotSequence ;' -and (Tokens $core.Members[1]) -ceq 'internal uint Current { get { return receivedGhostShotSequence ; } }') 'raw/default/API'
$state=Named $core $meth TryReceiveState;$end=Named $core $meth ObserveEnd
Assert ((Tokens $state.Body) -ceq '{ if ( sequence != receivedGhostShotSequence && ! SourceTickCodec . IsNewer ( sequence , receivedGhostShotSequence ) ) return false ; if ( sequence != receivedGhostShotSequence ) state . clientEndedGhostShotSeq . Clear ( ) ; receivedGhostShotSequence = sequence ; state . receivedGhostShotSequenceKnown = true ; return true ; }') 'State clear / value / known order'
Assert ((Tokens $end.Body) -ceq '{ if ( ! SourceTickCodec . IsNewer ( sequence , receivedGhostShotSequence ) ) return ; state . clientEndedGhostShotSeq . Clear ( ) ; receivedGhostShotSequence = sequence ; state . receivedGhostShotSequenceKnown = true ; }') 'End clear / value / known order'
Assert ((Tokens (Named $core $meth ResetForNewRun).Body) -ceq '{ receivedGhostShotSequence = 0 ; }') 'reset changes more than run cursor'
$prepare=Named $LTree $meth PrepareCoopFloorLoad;$reset=Named $LTree $meth ResetCoopSession
$stmts=@($reset.Body.Statements|ForEach-Object {Tokens $_})
$ix=[array]::IndexOf($stmts,'PrepareCoopFloorLoad ( nextFloor : null ) ;')
Assert ($ix -ge 0 -and $stmts[$ix+1] -ceq 'ghostShotReceiveSequence . ResetForNewRun ( ) ;' -and $stmts[$ix+2] -ceq 'ClearGhostMinimapIcons ( ) ;') 'new-run position'
$floor=@($prepare.Body.Statements|Where-Object {(Tokens $_) -ceq 'RunCleanupStepIsolated ( phase , "ClearGhostShots" , delegate { ClearGhostShots ( ) ; } ) ;'})
Assert ($floor.Count -eq 1) 'ordinary floor cleanup'
$hs=Named $GTree $meth HandleGhostShotState;$he=Named $GTree $meth HandleGhostShotEnd
$eg=Named $GTree $meth EndGhostShot;$cg=Named $GTree $meth ClearGhostShots
# Compare unchanged packet handling and native lifetime code against the pre-change token digests.
$stateOriginal='if ( sequence != receivedGhostShotSequence && ! SourceTickCodec . IsNewer ( sequence , receivedGhostShotSequence ) ) return ; if ( sequence != receivedGhostShotSequence ) ghostShotState . clientEndedGhostShotSeq . Clear ( ) ; receivedGhostShotSequence = sequence ; ghostShotState . receivedGhostShotSequenceKnown = true ;'
$endOriginal='if ( SourceTickCodec . IsNewer ( terminal . SampleSequence , receivedGhostShotSequence ) ) { ghostShotState . clientEndedGhostShotSeq . Clear ( ) ; receivedGhostShotSequence = terminal . SampleSequence ; ghostShotState . receivedGhostShotSequenceKnown = true ; }'
Assert ((Digest ((Tokens $hs).Replace('if ( ! ghostShotReceiveSequence . TryReceiveState ( sequence , ghostShotState ) ) return ;',$stateOriginal))) -ceq 'C2C3F38223AAFB31C065E0F498695FB267375A1250BED59B2EE0452ACC99DF99') 'State call order/tail'
Assert ((Digest ((Tokens $he).Replace('ghostShotReceiveSequence . ObserveEnd ( terminal . SampleSequence , ghostShotState ) ;',$endOriginal).Replace('ghostShotReceiveSequence . Current','receivedGhostShotSequence'))) -ceq 'D3EC2582C0854EE7457C499BCDD121790F611AFD3AB706F08D66BD315DA46A87') 'End dispatch/order'
Assert ((Digest ((Tokens $eg).Replace('ghostShotReceiveSequence . Current','receivedGhostShotSequence'))) -ceq '7D97D8C38D07DF7F1B706691320DAB80164C6BC4E4081D1633A3841E39536531') 'end receipt semantics'
Assert ((Digest ((Tokens $cg).Replace('ghostShotReceiveSequence . Current','receivedGhostShotSequence'))) -ceq '80BF614F850C4B084DB789E0ED787E4F3C646E1889101CBBA049639E6D6B3848') 'floor/seat-clear semantics'
Assert ((Digest (Tokens (Named $GTree $meth GhostShotCollision))) -ceq '878CACFF2148E782F9DA6EC2433159D2FAEDD15DD77BF74A30E02AEB0A64D94D') 'collision try/finally'
Assert ((Digest (Tokens $trees['EtgMultiplayerGhostShotWire.cs'])) -ceq '41FBFD82DAEB56A7DE98932E78699CCDCB837BD5AD0291B77DB867EE4EF545C9') 'wire layout'
$codec=Named (Named $trees['EtgMultiplayerProtocol.cs'] 'StructDeclarationSyntax' SourceTickCodec) $meth IsNewer
# Strict C#5 in memory. Only Unity presentation and unrelated plugin services are stubs.
$h=@'
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
namespace EtgMultiplayer {
 public class GameObject {public Transform transform=new Transform();public void SetActive(bool active){}}
 public class Transform {public Vector3 position;}
 public struct Vector3 {public float x,y,z;public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}}
 public struct Vector2 {public static Vector2 zero {get{return new Vector2();}}}
 public class Material{} public class SpeculativeRigidbody {public bool enabled; public Vector2 Velocity;}
 public class tk2dBaseSprite {public void UpdateZDepth(){}}
 public static class WireProtocol {public const uint Magic=0x4D475445;}
 public static class SourceTickCodec { @CODEC@ }
 public partial class EtgMultiplayerPlugin {
 const byte ProtocolRevision=17;bool IsClient,hosting,sessionStarted;int myFloor=1,mySlot=1;
 class CoopLife {public Guid identity=Guid.Empty;public bool downed=true;public int deaths=1;}
 readonly Dictionary<int,CoopLife> coopLives=new Dictionary<int,CoopLife>();
 void CreateGhostShotView(GhostShot shot,bool physical){shot.view=new GameObject();shot.sprite=new tk2dBaseSprite();}
 void BroadcastWorldPacket(byte[] b){throw new Exception("unexpected send");}
 @MEMBERS@
 void PrepareCoopFloorLoad(int? nextFloor){ClearGhostShots();} void FullReset(){ @RUN@ }
 static int checks;static void C(bool b,string s){if(!b)throw new Exception(s);checks++;}
 void State(uint seq,uint id){HandleGhostShotState(GhostShotWire.BuildState(17,seq,new List<GhostShotFrame>{new GhostShotFrame{Id=id,Slot=1,Episode=1,RequestSequence=1}}));}
 void End(uint seq,uint id){HandleGhostShotEnd(GhostShotWire.BuildEnd(17,new GhostShotTerminal{SampleSequence=seq,Id=id,Slot=1,Outcome=GhostShotWire.Wall}));}
 public static int Check(){
  checks=0;var p=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin();p.IsClient=true;q.IsClient=true;
  var s=p.ghostShotState;var a=p.ghostShotReceiveSequence;var b=q.ghostShotReceiveSequence;
  p.coopLives[1]=new CoopLife();q.coopLives[1]=new CoopLife();
  C(!Object.ReferenceEquals(a,b)&&a.Current==0&&b.Current==0&&!s.receivedGhostShotSequenceKnown,"instance/default");
  p.End(0,8);C(s.receivedGhostShotSequenceKnown&&s.clientEndedGhostShotSeq[8]==0,"first End(0)");
  p.State(0,8);C(!s.ghostShots.ContainsKey(8)&&s.clientEndedGhostShotSeq.ContainsKey(8),"equal shard cannot resurrect terminal");
  p.State(0,9);C(s.ghostShots.ContainsKey(9),"equal sibling accepted");
  p.ClearGhostShots(1);C(s.clientSlotClearedSeq[1]==0&&s.clientEndedGhostShotSeq[9]==0,"zero is a valid barrier");
  p.State(0,10);C(!s.ghostShots.ContainsKey(10),"seat barrier");
  p.State(12,10);C(a.Current==12&&s.clientEndedGhostShotSeq.Count==0&&s.clientSlotClearedSeq.Count==0&&s.ghostShots.Count==1,"new state");
  p.End(12,11);p.State(11,11);p.State(0x8000000cu,12);C(a.Current==12&&s.ghostShots.Count==1&&s.clientEndedGhostShotSeq.Count==1,"stale/half state");
  p.End(11,42);p.End(0x8000000cu,43);C(a.Current==12&&!s.clientEndedGhostShotSeq.ContainsKey(42)&&s.clientEndedGhostShotSeq.Count==1,"stale/half End");
  p.End(11,10);C(!s.ghostShots.ContainsKey(10)&&s.clientEndedGhostShotSeq[10]==12,"old End still retires live shot at current watermark");
  p.End(13,47);C(a.Current==13&&s.clientEndedGhostShotSeq.Count==1&&s.clientEndedGhostShotSeq[47]==13,"new End");
  p.PrepareCoopFloorLoad(2);C(a.Current==13&&!s.receivedGhostShotSequenceKnown&&s.clientEndedGhostShotSeq.Count==0,"floor clear retains watermark");
  p.State(12,14);C(!s.receivedGhostShotSequenceKnown&&s.ghostShots.Count==0,"floor doesn't accept stale");
  p.State(13,14);C(s.receivedGhostShotSequenceKnown&&s.ghostShots.Count==1,"equal floor sample rearms known");
  q.State(4,15);p.FullReset();C(a.Current==0&&!s.receivedGhostShotSequenceKnown&&b.Current==4&&q.ghostShotState.ghostShots.Count==1,"full-run/isolation");
  p.State(0x7fffffffu,15);p.End(0xfffffffeu,16);p.State(0xffffffffu,17);p.End(0u,18);
  C(a.Current==0&&s.receivedGhostShotSequenceKnown&&s.clientEndedGhostShotSeq.Count==1&&s.clientEndedGhostShotSeq[18]==0,"wrapped End");
  p.State(0xffffffffu,19);C(!s.ghostShots.ContainsKey(19)&&a.Current==0,"old across wrap");
  p.State(1,20);C(a.Current==1&&s.ghostShots.ContainsKey(20)&&s.clientEndedGhostShotSeq.Count==0,"postwrap State");
  var host=new EtgMultiplayerPlugin();host.End(0,99);C(!host.ghostShotState.receivedGhostShotSequenceKnown&&host.ghostShotState.clientEndedGhostShotSeq.Count==0,"host equal End");
  host.End(5,99);C(host.ghostShotReceiveSequence.Current==5&&host.ghostShotState.receivedGhostShotSequenceKnown&&host.ghostShotState.clientEndedGhostShotSeq.Count==0,"host newer End");
  return checks;
 }
}}
namespace UnityEngine {public static class Object {public static void Destroy(object o){}}}
'@
$members=@((Named $GTree $class GhostShot),(Named $GTree $class GhostShotEmitter),(Named $GTree $class GhostShotState),$core,(Named $GTree $var ghostShotState).Parent.Parent,(Named $GTree $var ghostShotReceiveSequence).Parent.Parent,$hs,$he,$eg,$cg)
$h=$h.Replace('@MEMBERS@',(($members|ForEach-Object {$_.ToString()}) -join [Environment]::NewLine)).Replace('@CODEC@',$codec.ToString()).Replace('@RUN@',($reset.Body.Statements[$ix].ToString()+' '+$reset.Body.Statements[$ix+1].ToString()))
foreach($file in 'EtgMultiplayerGhostShotWire.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerPacketSlice.cs'){$h+=[Environment]::NewLine+$trees[$file].Members[0].ToString()}
Add-Type -TypeDefinition $h -CompilerOptions '/langversion:5','/nowarn:0414,0649' -ErrorAction Stop
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::Check()
Write-Output "PASS W13-02 all_src=$($files.Count) CSharp5 owner=1 fields=1 raw_refs=$($counts.raw) sites=$($counts.sites) outside_raw_reads/writes/ref/out=0 mutable_escapes=0 negatives=$neg projected_runtime_checks=$n State/End/order/floor/new-run/wrap/isolation/wire/try-finally=PASS"
