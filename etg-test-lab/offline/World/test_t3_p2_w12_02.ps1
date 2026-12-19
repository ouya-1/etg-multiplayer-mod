$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath (Join-Path $PSScriptRoot '../../..')).FullName
$src = Join-Path $root 'src'
$reset = Join-Path $src 'Gameplay\Combat\EtgMultiplayerGunSoulReset.cs'
$own = Join-Path $src 'Gameplay\Combat\EtgMultiplayerGunSoulResetOwnershipCore.cs'
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') { Add-Type -Path (Join-Path $PSHOME ($dll+'.dll')) }
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Must([bool]$ok,[string]$why) { if (!$ok) { throw $why } }
function Parse([string]$s,[string]$where) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opt,$where)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$where : $d" } }
    return $tree.GetRoot()
}
function Named($tree,[string]$kind,[string]$name) {
    $matches = @($tree.DescendantNodes() | Where-Object { $_.GetType().Name -eq $kind -and $_.Identifier.ValueText -ceq $name })
    Must ($matches.Count -eq 1) "Expected single $kind $name; found $($matches.Count)"
    return $matches[0]
}
function TokenText($node) { ($node.DescendantTokens() | ForEach-Object { $_.Text }) -join ' ' }
function Check-Sites($node,[string]$where,[hashtable]$counts) {
    foreach ($token in $node.DescendantTokens()) {
        $name = $token.ValueText
        if ($name -cnotin 'networkGunSoulBonfire','GunSoulBonfireHandleCore','gunSoulBonfireHandle') { continue }
        if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) {continue}
        $n=$token.Parent; $class=''; $method=''
        while ($null -ne $n) {
            if (!$method -and ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or $n -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax])) { $method=$n.Identifier.ValueText }
            if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]) { $class=$n.Identifier.ValueText; break }
            $n=$n.Parent
        }
        if ($name -ceq 'networkGunSoulBonfire') {
            Must ($class -ceq 'GunSoulBonfireHandleCore' -and $where -eq $reset) "External raw access: $where $class.$method"
            $counts.raw++; continue
        }
        if ($name -ceq 'GunSoulBonfireHandleCore') {
            Must ($where -eq $reset) "External owner type: $where"
            $counts.type++; continue
        }
        if ($token.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) {
            Must ($where -eq $reset -and $class -ceq 'EtgMultiplayerPlugin') 'Unexpected owner declaration'
            $counts.decl++; continue
        }
        $p=$token.Parent
        if ($p.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $p.Parent.Name -eq $p) { $p=$p.Parent }
        $op=$p.Parent.Name.Identifier.ValueText
        $key="$class/$method/$op"
        $allowed=@{
            'GunSoulBonfireRecoveryCore/ObserveActivation/Remember'=$reset
            'EtgMultiplayerPlugin/HandleGunSoulBonfire/Remember'=$reset
            'GunSoulResetHost/ClearPlayerAndBonfire/Clear'=$reset
            'GunSoulResetHost/BonfireRoom/Current'=$reset
        }
        Must ($allowed[$key] -eq $where) "Unexpected owner access $key in $where"
        Must (!$counts.ContainsKey($key)) "Duplicate owner access $key"
        $counts[$key]=1; $counts.sites++
    }
}
$counts=@{raw=0;type=0;decl=0;sites=0}
$files=@(Get-ChildItem -LiteralPath $src -File -Recurse -Force -Filter '*.cs')
foreach ($f in $files) {
    $s=[IO.File]::ReadAllText($f.FullName)
    $ast=Parse $s $f.FullName
    # The Unicode-escape alternative includes identifiers with nonliteral spellings.
    if ($s -cmatch 'networkGunSoulBonfire|GunSoulBonfireHandleCore|gunSoulBonfireHandle|\\[uU][0-9A-Fa-f]') { Check-Sites $ast $f.FullName $counts }
    if ($f.FullName -eq $reset) { $R=$ast }
    if ($f.FullName -eq $own) { $O=$ast }
}
Must ($counts.raw -eq 4 -and $counts.type -eq 3 -and $counts.decl -eq 1 -and $counts.sites -eq 4) "Owner inventory: $($counts | Out-String)"
$neg=0
foreach ($bad in 'networkGunSoulBonfire = null;','Leak(ref networkGunSoulBonfire);','Leak(out networkGunSoulBonfire);','var r = networkGunSoulBonfire;','gunSoulBonfireHandle.Remember(null);') {
    $rejected=$false
    try { Check-Sites (Parse "partial class EtgMultiplayerPlugin { void Injected() { $bad } }" 'negative') 'negative' @{} }
    catch { if ($_.Exception.Message -notmatch '^External raw access:|^Unexpected owner access ') { throw }; $rejected=$true }
    Must $rejected "Accepted negative control: $bad"; $neg++
}
$cls = 'ClassDeclarationSyntax'; $meth='MethodDeclarationSyntax'
$core=Named $R $cls 'GunSoulBonfireHandleCore'
$recovery=Named $R $cls 'GunSoulBonfireRecoveryCore'
$bytes=Named $R 'StructDeclarationSyntax' 'GunSoulResetBytes'
$handle=Named $R $meth 'HandleGunSoulBonfire'
$post=Named $R $meth 'GunSoulBonfirePostfix'
$clear=Named $O $meth 'ClearGunSoulReset'
$target=Named $O $meth 'GunSoulResetTarget'
$field=Named $R 'VariableDeclaratorSyntax' 'gunSoulBonfireHandle'
Must ($field.Parent.Parent.ToString() -ceq 'private readonly GunSoulBonfireHandleCore gunSoulBonfireHandle = new GunSoulBonfireHandleCore();') 'Owner instance or initializer changed'
Must ($core.Members.Count -eq 4 -and $core.Modifiers.ToString() -ceq 'private sealed' -and $core.Members[0].ToString() -ceq 'private RoomHandler networkGunSoulBonfire;') 'Unexpected raw storage, initializer, or surface'
Must ($core.Members[1].ToString() -ceq 'internal RoomHandler Current { get { return networkGunSoulBonfire; } }' -and $core.Members[2].ToString() -ceq 'internal void Remember(RoomHandler room) { networkGunSoulBonfire = room; }' -and $core.Members[3].ToString() -ceq 'internal void Clear() { networkGunSoulBonfire = null; }') 'Mutable escape or altered command'
$hostType=Named $R 'StructDeclarationSyntax' 'GunSoulResetHost'
$bridge=Named $R $cls 'GunSoulResetOwnershipCore'
$service=Named $O $cls 'GunSoulResetOwnershipService'
$plan=Named $service $cls 'GunSoulResetPlan'
$playerClear=Named $hostType $meth 'ClearPlayerAndBonfire'
$bonfireRead=Named $hostType 'PropertyDeclarationSyntax' 'BonfireRoom'
Must ($bonfireRead.ExpressionBody -eq $null -and (TokenText $bonfireRead) -ceq 'internal RoomHandler BonfireRoom { get { return owner . gunSoulBonfireHandle . Current ; } }') 'Bonfire read bridge changed'
$tail=($clear.Body.Statements | ForEach-Object { $_.ToString() }) -join '|'
Must ($tail.EndsWith('gunSoulReset = null;|host.ClearPlayerAndBonfire();|gunSoulCompletedSequence = gunSoulSequence = 0;')) 'Service cleanup order'
$playerTail=($playerClear.Body.Statements | ForEach-Object { $_.ToString() }) -join '|'
Must ($playerTail -ceq 'owner.localRecoveryVitals.ClearGunSoulWait();|owner.bonfireRecovery.ForgetObservation();|owner.gunSoulBonfireHandle.Clear();|owner.bonfireRecovery.DiscardNotification();|owner.gunSoulBonfireReceipts.Clear();|owner.gunSoulVisitedRooms.Clear();|owner.bonfireRecovery.ResetSequence();') 'Host cleanup order'
$original=git --no-optional-locks --no-lazy-fetch -C $root show '6ce821e50:src/Gameplay/Combat/EtgMultiplayerGunSoulReset.cs'
Must ($LASTEXITCODE -eq 0) 'Missing local historical Harmony witness'
$oldReset=Parse ($original -join [char]10) 'W12 historical Reset'
foreach($method in 'InstallGunSoulResetHooks','GunSoulBonfirePostfix'){
    Must ((TokenText (Named $R $meth $method)) -ceq (TokenText (Named $oldReset $meth $method))) "Harmony/guard changed: $method"
}
$vitals=Parse ([IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerVitals.cs'))) 'Vitals'
$vitalsCore=Named $vitals $cls 'LocalRecoveryVitalsCore'
$world=Parse ([IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerGunSoulWorld.cs'))) 'GunSoulWorld'
$worldPort=Named $world 'StructDeclarationSyntax' 'GunSoulWorldRecoveryPort'
$wire=Parse ([IO.File]::ReadAllText((Join-Path $src 'Networking/EtgMultiplayerGunSoulResetWire.cs'))) 'GunSoulWire'
function Emit-Narrow($type,[string[]]$members){
    $pieces=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach($name in $members){
        $matches=@($type.Members | Where-Object {$_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name})
        Must ($matches.Count -eq 1) "Missing/ambiguous $($type.Identifier.ValueText).$name"
        $text=$matches[0].ToString()
        if($pieces.Add($text)){$text}
    }
}
$hosts = @(
 'internal struct GunSoulResetHost {'
 Emit-Narrow $hostType @('owner','GunSoulResetHost','ResetView','World','IsClient','BonfireRoom','ClearWorldRecovery','ClearPlayerAndBonfire')
 '} internal struct GunSoulWorldRecoveryPort {'
 Emit-Narrow $worldPort @('owner','GunSoulWorldRecoveryPort','StopRoutine')
 '} private static class GunSoulResetOwnershipCore {'
 Emit-Narrow $bridge @('Current','GunSoulResetTarget')
 '} private sealed class LocalRecoveryVitalsCore {'
 Emit-Narrow $vitalsCore @('localGunSoulWaiting','ClearGunSoulWait')
 '}'
 (Named $vitals 'VariableDeclaratorSyntax' 'localRecoveryVitals').Parent.Parent.ToString()
 (Named $R 'VariableDeclaratorSyntax' 'gunSoulResetOwnership').Parent.Parent.ToString()
 (Named $R 'PropertyDeclarationSyntax' 'gunSoulReset').ToString()
 (Named $R $meth 'ClearGunSoulReset').ToString()
) -join [Environment]::NewLine
$views=(Named $O 'InterfaceDeclarationSyntax' 'GunSoulResetReadView').ToString()+[Environment]::NewLine+(Named $O 'StructDeclarationSyntax' 'GunSoulResetFrameView').ToString()
$wireFields=(Emit-Narrow (Named $wire $cls 'GunSoulResetWire') @('BonfireMessage','AckMessage')) -join [Environment]::NewLine
$serviceFields=(Emit-Narrow $service @('gunSoulSequence','gunSoulCompletedSequence','gunSoulReset','gunSoulRoutine','View')) -join [Environment]::NewLine
$running=Named $service $meth 'RunningPlan'
$h=@'
using System; using System.Collections; using System.Collections.Generic; using System.Runtime.InteropServices;
namespace EtgMultiplayer { using GunSoulResetHost = EtgMultiplayerPlugin.GunSoulResetHost;
public struct IntVector2 {
 public int x,y; public IntVector2(int x,int y){this.x=x;this.y=y;}
 public static bool operator ==(IntVector2 a,IntVector2 b){return a.x==b.x && a.y==b.y;}
 public static bool operator !=(IntVector2 a,IntVector2 b){return !(a==b);}
 public override bool Equals(object obj){return obj is IntVector2 && this==(IntVector2)obj;}
 public override int GetHashCode(){return x^y;}
}
public class RoomHandler { public Area area=new Area(); public RoomHandler(int x,int y){area.basePosition=new IntVector2(x,y);} }
public class Area { public IntVector2 basePosition; }
public class GameObject { public Transform transform=new Transform(); public GameObject(RoomHandler r){transform.position.room=r;} }
public class Transform {public Position position=new Position();}
public class Position {public RoomHandler room; public int reads; public RoomHandler GetAbsoluteRoom(){reads++;return room;}}
public class GunSoulRecovery {public uint bonfireSequence;public bool bonfirePending;public IntVector2 pendingBonfireRoom;}
public class DungeonData {public RoomHandler fallback,lookup;public int reads;public RoomHandler Entrance{get{reads++;return fallback;}}public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 p){return lookup;}}
public class Dungeon {public DungeonData data=new DungeonData();}
public class GameManager {public static GameManager Instance=new GameManager();public static bool HasInstance=true;public Dungeon Dungeon=new Dungeon();public PlayerController PrimaryPlayer=new PlayerController();public void ForceUnpause(){}public bool PreventPausing;}
public enum PlayerInputState { AllInput } public class PlayerController { public PlayerInputState CurrentInputState; }
public class Pixelator {public static Pixelator Instance=new Pixelator();public void FadeToBlack(float f,bool b){}}
public static class Time {public static float unscaledTime;}
public static class ExtraLifeItem {public static GameObject LastActivatedBonfire;}
public class PeerHandle {}
@VIEWS@
public static class GunSoulResetWire { @WIRE@ public class Frame { public byte phase,selected; public uint topologyCut; } public class Step {} }
public partial class EtgMultiplayerPlugin {
 const uint Magic=0x1af1358e; const byte ProtocolRevision=17;
 static EtgMultiplayerPlugin Instance; bool IsClient,sessionStarted=true;
 PeerHandle manualPeer=new PeerHandle(),sentPeer;byte[] sent;int sends;
 void StopCoroutine(IEnumerator r){} void ClearGunSoulWorldRecovery(){}
 void SendWorldPacket(byte[] b,PeerHandle p){sent=b;sentPeer=p;sends++;}
 readonly GunSoulBonfireRecoveryCore bonfireRecovery=new GunSoulBonfireRecoveryCore();
@HOSTS@
 readonly Dictionary<int,uint> gunSoulBonfireReceipts=new Dictionary<int,uint>();readonly HashSet<RoomHandler> gunSoulVisitedRooms=new HashSet<RoomHandler>();
@BYTES@
@FIELD@
@CORE@
@RECOVERY@
@POST@
@HANDLE@

 static int checks;
 static void C(bool ok,string message){if(!ok) throw new Exception(message);checks++;}
 static void Activate(EtgMultiplayerPlugin p,GameObject fire){Instance=p;ExtraLifeItem.LastActivatedBonfire=fire;GunSoulBonfirePostfix();}
 void Receive(uint seq,int slot,RoomHandler lookup,IntVector2 origin,PeerHandle peer,bool ack) {
 var packet=new byte[16];BitConverter.GetBytes(seq).CopyTo(packet,8);BitConverter.GetBytes((short)origin.x).CopyTo(packet,12);BitConverter.GetBytes((short)origin.y).CopyTo(packet,14);
 var before=sends;GameManager.Instance.Dungeon.data.lookup=lookup;HandleGunSoulBonfire(packet,slot,peer);
 C(sends==before+(ack?1:0),"ACK count for "+slot+":"+seq);
 if(ack) C(sent.Length==12 && BitConverter.ToUInt32(sent,0)==Magic && sent[4]==0xF1 && sent[5]==4 && sent[6]==0 && sent[7]==ProtocolRevision && BitConverter.ToUInt32(sent,8)==seq && sentPeer==peer,"ACK bytes or peer");
 }
 public static int Run(){
 checks=0;var h=new EtgMultiplayerPlugin();var c=new EtgMultiplayerPlugin();c.IsClient=true;
 var d=GameManager.Instance.Dungeon.data;var a=new RoomHandler(12,-38);var b=new RoomHandler(-3,65);var e=new RoomHandler(0,0);
 d.fallback=e;var fire=new GameObject(a);var other=new GameObject(b);var peer=new PeerHandle();
 C(h.gunSoulBonfireHandle.Current==null && c.gunSoulBonfireHandle.Current==null,"defaults");
 Instance=null;C(GunSoulResetOwnershipCore.GunSoulResetTarget(d)==e,"no plugin");
 Instance=h;C(GunSoulResetOwnershipCore.GunSoulResetTarget(d)==e,"no plan");
 h.gunSoulResetOwnership.FixturePlan(false, null);C(GunSoulResetOwnershipCore.GunSoulResetTarget(d)==e,"not running");
 h.gunSoulResetOwnership.FixturePlan(true, null); C(GunSoulResetOwnershipCore.GunSoulResetTarget(d)==e && h.gunSoulResetOwnership.FixtureTarget==e,"empty authority");
 Activate(h,fire);int reads=d.reads;C(h.gunSoulBonfireHandle.Current==a && !h.bonfireRecovery.HasPending && h.bonfireRecovery.Sequence==0,"authority observation");
 C(GunSoulResetOwnershipCore.GunSoulResetTarget(d)==a && d.reads==reads,"lazy entrance");
 Activate(h,fire);C(fire.transform.position.reads==1,"same observation dedupe");
 Activate(h,other);C(h.gunSoulBonfireHandle.Current==b,"new observation");
 Activate(c,fire);C(c.gunSoulBonfireHandle.Current==null && c.bonfireRecovery.Sequence==1 && c.bonfireRecovery.HasPending && h.gunSoulBonfireHandle.Current==b,"client reports without recording");
 Activate(c,fire);C(c.bonfireRecovery.Sequence==1,"no duplicate client report");
 c.bonfireRecovery.ResendIfDue(c);var n=c.sent;
 C(n.Length==16 && BitConverter.ToUInt32(n,0)==Magic && n[4]==0xF2 && n[5]==0 && n[6]==0 && n[7]==ProtocolRevision && BitConverter.ToUInt32(n,8)==1 && BitConverter.ToInt16(n,12)==12 && BitConverter.ToInt16(n,14)==-38 && c.sentPeer==c.manualPeer,"client wire");
 c.bonfireRecovery.ResendIfDue(c);C(c.sends==1,"resend throttle");Time.unscaledTime=.15f;c.bonfireRecovery.ResendIfDue(c);C(c.sends==2 && c.sent==n,"resend");
 c.bonfireRecovery.Acknowledge(2);C(c.bonfireRecovery.HasPending,"wrong ACK");c.bonfireRecovery.Acknowledge(1);C(!c.bonfireRecovery.HasPending,"matching ACK");
 c.gunSoulResetOwnership.FixturePlan(true, null);C(GunSoulResetOwnershipCore.GunSoulResetTarget(d)==null && d.reads==reads,"client no fallback");
 c.gunSoulResetOwnership.FixturePlan(true, a);C(GunSoulResetOwnershipCore.GunSoulResetTarget(d)==a,"client target retained");
 h.Receive(0,1,a,a.area.basePosition,peer,false);h.Receive(1,1,null,a.area.basePosition,peer,false);h.Receive(1,1,a,b.area.basePosition,peer,false);
 C(h.gunSoulBonfireHandle.Current==b && h.gunSoulBonfireReceipts.Count==0,"invalid receipts");
 h.Receive(10,1,a,a.area.basePosition,peer,true);C(h.gunSoulBonfireHandle.Current==a && h.gunSoulBonfireReceipts[1]==10,"accepted");
 h.Receive(10,1,b,b.area.basePosition,peer,true);h.Receive(9,1,b,b.area.basePosition,peer,true);h.Receive(0x8000000a,1,b,b.area.basePosition,peer,true);
 C(h.gunSoulBonfireHandle.Current==a && h.gunSoulBonfireReceipts[1]==10,"duplicate, stale and half range");
 h.Receive(1,2,b,b.area.basePosition,peer,true);C(h.gunSoulBonfireHandle.Current==b && h.gunSoulBonfireReceipts[2]==1 && h.gunSoulBonfireReceipts[1]==10,"per-slot");
 h.Receive(0x7ffffff0,3,a,a.area.basePosition,peer,true);h.Receive(0xffffffe0,3,b,b.area.basePosition,peer,true);h.Receive(1,3,a,a.area.basePosition,peer,true);C(h.gunSoulBonfireHandle.Current==a && h.gunSoulBonfireReceipts[3]==1,"wrap accepts");
 h.Receive(0xfffffff0,3,b,b.area.basePosition,peer,true);C(h.gunSoulBonfireHandle.Current==a && h.gunSoulBonfireReceipts[3]==1,"old after wrap");
 Activate(c,other);C(c.bonfireRecovery.HasPending && c.bonfireRecovery.Sequence==2,"pending before reset");h.ClearGunSoulReset();
 C(h.gunSoulBonfireHandle.Current==null && h.gunSoulBonfireReceipts.Count==0 && c.bonfireRecovery.HasPending,"isolated reset");
 h.gunSoulResetOwnership.FixturePlan(true, null);Instance=h;C(GunSoulResetOwnershipCore.GunSoulResetTarget(d)==e,"post-clear fallback");
 Activate(h,other);C(h.gunSoulBonfireHandle.Current==b,"same fire after clear");h.Receive(1,1,a,a.area.basePosition,peer,true);C(h.gunSoulBonfireHandle.Current==a,"fresh receipt after clear");
 c.ClearGunSoulReset();C(!c.bonfireRecovery.HasPending && c.bonfireRecovery.Sequence==0 && h.gunSoulBonfireHandle.Current==a,"client reset");
 Activate(c,other);C(c.bonfireRecovery.HasPending && c.bonfireRecovery.Sequence==1 && c.gunSoulBonfireHandle.Current==null,"client same fire after reset");
 return checks;
 }
 }
 internal sealed class GunSoulResetOwnershipService {
 @SERVICE@
 @PLAN@
 internal void FixturePlan(bool running, RoomHandler target) { gunSoulReset = new GunSoulResetPlan { running=running,target=target }; }
 internal RoomHandler FixtureTarget { get { return gunSoulReset.target; } }
 @RUNNING@
 @CLEAR@
 @TARGET@
 }
 }
'@
foreach ($entry in @{BYTES=$bytes;FIELD=$field.Parent.Parent;CORE=$core;RECOVERY=$recovery;POST=$post;HANDLE=$handle;CLEAR=$clear;TARGET=$target;HOSTS=$hosts;WIRE=$wireFields;SERVICE=$serviceFields;PLAN=$plan;VIEWS=$views;RUNNING=$running}.GetEnumerator()) {
    $h=$h.Replace("@$($entry.Key)@",$entry.Value.ToString())
}
Add-Type -TypeDefinition $h -CompilerOptions '/langversion:5','/nowarn:0414,0649' -ErrorAction Stop
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output "PASS W12-02: all_src=$($files.Count) CSharp5; raw_fields=1 external_raw_reads/writes/ref/out=0 owner_sites=4 mutable_collection_escapes=0; negatives=$neg runtime_checks=$n; reset_order/Harmony/ACK/report/isolation=PASS"
