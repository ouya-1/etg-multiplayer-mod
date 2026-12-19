#requires -Version 7
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$g=Join-Path $root 'src\Gameplay\ItemsAndOther\Coop\EtgMultiplayerGhostShots.cs'
$hostPath=Join-Path $root 'src\Gameplay\ItemsAndOther\Coop\EtgMultiplayerGhostDamage.cs'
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
$ownerField='private readonly GhostShotReceiveSequenceCore ghostShotReceiveSequence = new GhostShotReceiveSequenceCore ( ) ;'
$ownerGetter='internal GhostShotReceiveSequenceCore GhostShotSequence { get { return ghostShotReceiveSequence ; } }'
$coreAlias='using GhostShotReceiveSequenceCore = EtgMultiplayer . GhostShotReplication . GhostShotReceiveSequenceCore ;'
function Check-Sites($ast,$path,$counts) {
    foreach($t in $ast.DescendantTokens()){
        if($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken){continue}
        $k=$t.ValueText
        if($k -cnotin 'receivedGhostShotSequence','ghostShotReceiveSequence','GhostShotReceiveSequenceCore','GhostShotSequence'){continue}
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
            if(!$class){
                $using=@($n.Ancestors()|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.UsingDirectiveSyntax]})
                Assert ($using.Count -eq 1 -and $path -eq $hostPath -and (Tokens $using[0]) -ceq $coreAlias) "outside type: $path"
                $counts.aliasTokens++;continue
            }
            if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]){
                Assert ($path -eq $g -and $n.Parent.Identifier.ValueText -ceq 'GhostShotReplication') "outside type: $path"
            } elseif($n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]){
                Assert ($path -eq $hostPath -and $class -ceq 'EtgMultiplayerPlugin' -and (Tokens $n.Parent) -ceq $ownerGetter) 'invalid facade type'
                $counts.facadeTypes++;continue
            } else {
                $field=@($n.Ancestors()|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]})
                Assert ($path -eq $hostPath -and $class -ceq 'EtgMultiplayerPlugin' -and $field.Count -eq 1 -and (Tokens $field[0]) -ceq $ownerField) "outside type: $path"
            }
            $counts.types++;continue
        }
        if($k -ceq 'ghostShotReceiveSequence'){
            if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]){
                Assert ($class -ceq 'EtgMultiplayerPlugin' -and $path -eq $hostPath -and (Tokens $n.Parent.Parent) -ceq $ownerField) 'owner declaration'
                $counts.fields++;continue
            }
            if($n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax]){
                $getter=@($n.Ancestors()|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]})
                Assert ($path -eq $hostPath -and $class -ceq 'EtgMultiplayerPlugin' -and $getter.Count -eq 1 -and (Tokens $getter[0]) -ceq $ownerGetter) 'owner escape: return'
                $counts.getterReads++;continue
            }
            Assert ($class -ceq 'EtgMultiplayerPlugin') "owner escape: $method"
            $owner=$n
        } else {
            if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]){
                Assert ($path -eq $hostPath -and $class -ceq 'EtgMultiplayerPlugin' -and (Tokens $n) -ceq $ownerGetter) 'owner escape: facade'
                $counts.getters++;continue
            }
            $owner=$n.Parent
            Assert ($path -eq $g -and $class -ceq 'GhostShotReplication' -and $owner -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and (Tokens $owner) -ceq 'host . GhostShotSequence') "owner escape: $method"
        }
        $m=$owner.Parent
        Assert ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $m.Expression -eq $owner) "owner escape: $method"
        $op=$m.Name.Identifier.ValueText
        $key="$method/$op"
        if($op -ceq 'Current'){
            $context=Tokens $m.Parent
            Assert ($context -cin @('terminal . SampleSequence == host . GhostShotSequence . Current','host . GhostShotData . clientEndedGhostShotSeq [ shot . frame . Id ] = host . GhostShotSequence . Current','host . GhostShotData . clientSlotClearedSeq [ slot ] = host . GhostShotSequence . Current')) 'illegal Current access'
        } else {Assert ($m.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $m.Parent.Expression -eq $m) 'command captured'}
        $allowed=@{'HandleGhostShotState/TryReceiveState'=$g;'HandleGhostShotEnd/ObserveEnd'=$g;'HandleGhostShotEnd/Current'=$g;'EndGhostShot/Current'=$g;'ClearGhostShots/Current'=$g;'ResetCoopSession/ResetForNewRun'=$l}
        Assert ($allowed[$key] -eq $path -and (($k -ceq 'ghostShotReceiveSequence') -eq ($key -ceq 'ResetCoopSession/ResetForNewRun'))) "outside owner site: $key"
        Assert (!$counts.ContainsKey($key)) "duplicate $key";$counts[$key]=1;$counts.sites++
    }
}
$counts=@{raw=0;fields=0;types=0;sites=0;aliasTokens=0;facadeTypes=0;getters=0;getterReads=0}
$trees=@{}
$src=Join-Path $root 'src'
$files=@(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach($f in $files){
    $s=[IO.File]::ReadAllText($f.FullName);$ast=Parse $s $f.FullName
    if($s -cmatch 'receivedGhostShotSequence|ghostShotReceiveSequence|GhostShotReceiveSequenceCore|GhostShotSequence|\\[uU][0-9A-Fa-f]'){Check-Sites $ast $f.FullName $counts}
    if($f.FullName -in $g,$l,$hostPath -or $f.Name -in 'EtgMultiplayerProtocol.cs','EtgMultiplayerGhostShotWire.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerPacketSlice.cs','EtgMultiplayerIdentity.cs','EtgMultiplayerSessionAuthorityAccess.cs'){$trees[$f.Name]=$ast}
}
Assert ($counts.fields -eq 1 -and $counts.sites -eq 6 -and $counts.types -eq 3 -and $counts.raw -eq 9) "inventory $($counts | Out-String)"
Assert ($counts.aliasTokens -eq 2 -and $counts.facadeTypes -eq 1 -and $counts.getters -eq 1 -and $counts.getterReads -eq 1) 'only the audited host alias and read-only owner bridge'
$neg=0
foreach($bad in 'receivedGhostShotSequence = 3;','M(out receivedGhostShotSequence);','M(ref receivedGhostShotSequence);','Hold(ghostShotReceiveSequence);','ghostShotReceiveSequence.Current = 2;','M(out ghostShotReceiveSequence.Current);','M(ref ghostShotReceiveSequence.Current);'){
    $rejected=$false
    try {Check-Sites (Parse "partial class EtgMultiplayerPlugin { void EndGhostShot(){ $bad } }" $hostPath) $hostPath @{}}
    catch {if($_.Exception.Message -notmatch '^outside raw access|^owner escape|^illegal Current access'){throw};$rejected=$true}
    Assert $rejected "negative accepted: $bad";$neg++
}
# The old direct-owner attacks and the extracted class's outward-facing bridge must both be rejected.
foreach($case in @(
    @('Hold(host.GhostShotSequence);','^owner escape:'),
    @('host.GhostShotSequence.Current = 2;','^illegal Current access'),
    @('M(out host.GhostShotSequence.Current);','^illegal Current access'),
    @('M(ref host.GhostShotSequence.Current);','^illegal Current access'),
    @('host.GhostShotSequence.ResetForNewRun();','^outside owner site:')
)){
    $rejected=$false
    try {Check-Sites (Parse ("internal static class GhostShotReplication { static void EndGhostShot(EtgMultiplayerPlugin host){ "+$case[0]+" } }") $g) $g @{}}
    catch {if($_.Exception.Message -notmatch $case[1]){throw};$rejected=$true}
    Assert $rejected "negative accepted: $($case[0])";$neg++
}
$GTree=$trees['EtgMultiplayerGhostShots.cs'];$LTree=$trees['EtgMultiplayerLifecycle.cs'];$HTree=$trees['EtgMultiplayerGhostDamage.cs']
$class='ClassDeclarationSyntax';$meth='MethodDeclarationSyntax';$var='VariableDeclaratorSyntax';$prop='PropertyDeclarationSyntax'
$replica=Named $GTree $class GhostShotReplication
$plugin=Named $HTree $class EtgMultiplayerPlugin
Assert ($replica.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and $replica.Modifiers.ToString() -ceq 'internal static') 'standalone replication owner'
$core=Named $replica $class GhostShotReceiveSequenceCore
Assert ($core.Parent -eq $replica -and $core.Modifiers.ToString() -ceq 'internal sealed' -and $core.Members.Count -eq 5 -and (Tokens $core.Members[0]) -ceq 'private uint receivedGhostShotSequence ;' -and (Tokens $core.Members[1]) -ceq 'internal uint Current { get { return receivedGhostShotSequence ; } }') 'raw/default/API'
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
$leafs=@{};$forwards=@{}
foreach($name in 'HandleGhostShotState','HandleGhostShotEnd','EndGhostShot','ClearGhostShots','GhostShotCollision','CreateGhostShotView'){
    $leaf=Named $replica $meth $name;$stub=Named $plugin $meth $name
    $leafHead=((Tokens $leaf) -split ' \{ ',2)[0];$stubHead=((Tokens $stub) -split ' \{ ',2)[0]
    Assert ($leafHead -ceq $stubHead.Replace('private void ','internal static void ').Replace(' ( ',' ( EtgMultiplayerPlugin host , ')) "signature bridge: $name"
    $params=($stub.ParameterList.Parameters|ForEach-Object {$_.Identifier.Text}) -join ' , '
    Assert ((Tokens $stub.Body) -ceq "{ GhostShotReplication . $name ( this , $params ) ; }") "forwarding stub: $name"
    $leafs[$name]=$leaf;$forwards[$name]=$stub
}
$hs=$leafs.HandleGhostShotState;$he=$leafs.HandleGhostShotEnd;$eg=$leafs.EndGhostShot;$cg=$leafs.ClearGhostShots
$gateProps=[ordered]@{GhostShotClientFloor='myFloor';GhostShotLocalSlot='mySlot';GhostShotHosting='hosting';GhostShotSessionStarted='sessionStarted';GhostShotClient='IsClient';GhostShotData='ghostShotState';GhostShotSequence='ghostShotReceiveSequence'}
$propNodes=@(foreach($key in $gateProps.Keys){
    $property=Named $plugin $prop $key
    Assert ((Tokens $property.AccessorList) -ceq "{ get { return $($gateProps[$key]) ; } }") "host getter: $key"
    $property
})
$clientOwner=Named $plugin $meth GhostShotClientOwner
Assert ((Tokens $clientOwner) -ceq 'internal bool GhostShotClientOwner ( int slot , int episode , out System . Guid identity ) { CoopLife life ; identity = System . Guid . Empty ; if ( ! coopLives . TryGetValue ( slot , out life ) || ! life . downed || life . deaths != episode ) return false ; identity = life . identity ; return true ; }') 'client owner admission/identity'
$send=Named $plugin $meth BroadcastGhostShotPacket
Assert ((Tokens $send) -ceq 'internal void BroadcastGhostShotPacket ( byte [  ] packet ) { BroadcastWorldPacket ( packet ) ; }') 'broadcast forwarding'
$damage=Named $plugin $meth ApplyGhostShotDamage
Assert ((Tokens $damage.ParameterList) -ceq '( HealthHaver health , float damage , Vector2 velocity , CollisionData collision )') 'damage bridge signature'
$aliasRevision=Named (Named $trees['EtgMultiplayerSessionAuthorityAccess.cs'] $class EtgMultiplayerPlugin) $var ProtocolRevision
$identityRevision=Named (Named $trees['EtgMultiplayerIdentity.cs'] $class ParticipantIdentityFlow) $var ProtocolRevision
Assert ((Tokens $aliasRevision.Parent.Parent) -ceq 'private const byte ProtocolRevision = EtgMultiplayer . ParticipantIdentityFlow . ProtocolRevision ;' -and
    (Tokens $identityRevision.Parent.Parent) -ceq 'internal const byte ProtocolRevision = WireProtocol . Revision ;') 'wire revision bridge'

# Rejoin only verified extraction boundaries for comparison with the unchanged historical
# golden hashes. The runtime projection below compiles the unmodified leaf/host members.
function Legacy-Tokens($leaf){
    $name=$leaf.Identifier.ValueText
    $t=(Tokens $leaf).Replace("internal static void $name ( EtgMultiplayerPlugin host , ","private void $name ( ")
    if($name -ceq 'HandleGhostShotState'){
        $oldCheck='CoopLife life ; if ( ! coopLives . TryGetValue ( frame . Slot , out life ) || ! life . downed || life . deaths != frame . Episode ) continue ;'
        $t=$t.Replace('Guid identity ; if ( ! host . GhostShotClientOwner ( frame . Slot , frame . Episode , out identity ) ) continue ;',$oldCheck).Replace('identity = identity , floor =','identity = life . identity , floor =')
    }
    if($name -ceq 'GhostShotCollision'){
        $inline=(($damage.Body.Statements|ForEach-Object {Tokens $_}) -join ' ').Replace(' damage ',' GhostShotDamage ').Replace(' velocity ',' shot . velocity ')
        $t=$t.Replace('host . ApplyGhostShotDamage ( health , GhostShotDamage , shot . velocity , collision ) ;',$inline)
    }
    foreach($key in $gateProps.Keys){$t=$t.Replace("host . $key",$gateProps[$key])}
    return $t.Replace('host . BroadcastGhostShotPacket','BroadcastWorldPacket').Replace('WireProtocol . Revision','ProtocolRevision').Replace('CreateGhostShotView ( host , ','CreateGhostShotView ( ').Replace('EndGhostShot ( host , ','EndGhostShot ( ')
}
$stateOriginal='if ( sequence != receivedGhostShotSequence && ! SourceTickCodec . IsNewer ( sequence , receivedGhostShotSequence ) ) return ; if ( sequence != receivedGhostShotSequence ) ghostShotState . clientEndedGhostShotSeq . Clear ( ) ; receivedGhostShotSequence = sequence ; ghostShotState . receivedGhostShotSequenceKnown = true ;'
$endOriginal='if ( SourceTickCodec . IsNewer ( terminal . SampleSequence , receivedGhostShotSequence ) ) { ghostShotState . clientEndedGhostShotSeq . Clear ( ) ; receivedGhostShotSequence = terminal . SampleSequence ; ghostShotState . receivedGhostShotSequenceKnown = true ; }'
Assert ((Digest ((Legacy-Tokens $hs).Replace('if ( ! ghostShotReceiveSequence . TryReceiveState ( sequence , ghostShotState ) ) return ;',$stateOriginal))) -ceq 'C2C3F38223AAFB31C065E0F498695FB267375A1250BED59B2EE0452ACC99DF99') 'State call order/tail'
Assert ((Digest ((Legacy-Tokens $he).Replace('ghostShotReceiveSequence . ObserveEnd ( terminal . SampleSequence , ghostShotState ) ;',$endOriginal).Replace('ghostShotReceiveSequence . Current','receivedGhostShotSequence'))) -ceq 'D3EC2582C0854EE7457C499BCDD121790F611AFD3AB706F08D66BD315DA46A87') 'End dispatch/order'
Assert ((Digest ((Legacy-Tokens $eg).Replace('ghostShotReceiveSequence . Current','receivedGhostShotSequence'))) -ceq '7D97D8C38D07DF7F1B706691320DAB80164C6BC4E4081D1633A3841E39536531') 'end receipt semantics'
Assert ((Digest ((Legacy-Tokens $cg).Replace('ghostShotReceiveSequence . Current','receivedGhostShotSequence'))) -ceq '80BF614F850C4B084DB789E0ED787E4F3C646E1889101CBBA049639E6D6B3848') 'floor/seat-clear semantics'
Assert ((Digest (Legacy-Tokens $leafs.GhostShotCollision)) -ceq '878CACFF2148E782F9DA6EC2433159D2FAEDD15DD77BF74A30E02AEB0A64D94D') 'collision try/finally'
Assert ((Digest (Tokens $trees['EtgMultiplayerGhostShotWire.cs'])) -ceq '41FBFD82DAEB56A7DE98932E78699CCDCB837BD5AD0291B77DB867EE4EF545C9') 'wire layout'
$codec=Named (Named $trees['EtgMultiplayerProtocol.cs'] 'StructDeclarationSyntax' SourceTickCodec) $meth IsNewer
# Strict C#5 in memory. Only Unity presentation and unrelated plugin services are stubs.
$h=@'
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
@ALIASES@
namespace EtgMultiplayer {
 public class GameObject {public Transform transform=new Transform();public void SetActive(bool active){}}
 public class Transform {public Vector3 position;}
 public struct Vector3 {public float x,y,z;public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}}
 public struct Vector2 {public static Vector2 zero {get{return new Vector2();}}}
 public class Material{} public class SpeculativeRigidbody {public bool enabled; public Vector2 Velocity;}
 public class tk2dBaseSprite {public void UpdateZDepth(){}}
 public static class WireProtocol { @WIRE@ }
 public static class SourceTickCodec { @CODEC@ }
 internal static class GhostShotReplication {
  @LEAVES@
  static void CreateGhostShotView(EtgMultiplayerPlugin host,GhostShot shot,bool physical){shot.view=new GameObject();shot.sprite=new tk2dBaseSprite();}
 }
 public partial class EtgMultiplayerPlugin {
  bool IsClient,hosting,sessionStarted;int myFloor=1,mySlot=1;
 class CoopLife {public Guid identity=Guid.Empty;public bool downed=true;public int deaths=1;}
 readonly Dictionary<int,CoopLife> coopLives=new Dictionary<int,CoopLife>();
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
  C(Object.ReferenceEquals(p.GhostShotSequence,a)&&Object.ReferenceEquals(q.GhostShotSequence,b)&&Object.ReferenceEquals(p.GhostShotData,s),"real host facades bind the right instance");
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
$aliases=@(foreach($name in 'GhostShot','GhostShotEmitter','GhostShotReceiveSequenceCore'){
    $u=@($HTree.Usings|Where-Object {$_.Alias -and $_.Alias.Name.Identifier.ValueText -ceq $name})
    Assert ($u.Count -eq 1 -and (Tokens $u[0]) -ceq "using $name = EtgMultiplayer . GhostShotReplication . $name ;") "nested type alias: $name"
    $u[0].ToString()
})
$wire=Named $trees['EtgMultiplayerProtocol.cs'] $class WireProtocol
$wireFields=@(foreach($name in 'Magic','Revision'){(Named $wire $var $name).Parent.Parent.ToString()})
$leaves=@((Named $replica $class GhostShot),(Named $replica $class GhostShotEmitter),$core,$hs,$he,$eg,$cg)
$members=@((Named $plugin $class GhostShotState),(Named $plugin $var ghostShotState).Parent.Parent,(Named $plugin $var ghostShotReceiveSequence).Parent.Parent,$clientOwner,$send)+$propNodes+@($forwards.HandleGhostShotState,$forwards.HandleGhostShotEnd,$forwards.EndGhostShot,$forwards.ClearGhostShots)
$h=$h.Replace('@ALIASES@',($aliases -join [Environment]::NewLine)).Replace('@WIRE@',($wireFields -join [Environment]::NewLine)).Replace('@LEAVES@',(($leaves|ForEach-Object {$_.ToString()}) -join [Environment]::NewLine))
$h=$h.Replace('@MEMBERS@',(($members|ForEach-Object {$_.ToString()}) -join [Environment]::NewLine)).Replace('@CODEC@',$codec.ToString()).Replace('@RUN@',($reset.Body.Statements[$ix].ToString()+' '+$reset.Body.Statements[$ix+1].ToString()))
foreach($file in 'EtgMultiplayerGhostShotWire.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerPacketSlice.cs'){$h+=[Environment]::NewLine+$trees[$file].Members[0].ToString()}
Add-Type -TypeDefinition $h -CompilerOptions '/langversion:5','/nowarn:0414,0649' -ErrorAction Stop
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::Check()
Write-Output "PASS W13-02 all_src=$($files.Count) CSharp5 owner=1 fields=1 raw_refs=$($counts.raw) sites=$($counts.sites) outside_raw_reads/writes/ref/out=0 mutable_escapes=0 negatives=$neg projected_runtime_checks=$n State/End/order/floor/new-run/wrap/isolation/wire/try-finally=PASS"
