$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath (Join-Path $PSScriptRoot '../../..')).FullName
$src = Join-Path $root 'src'
$reset = Join-Path $src 'Gameplay\Combat\EtgMultiplayerGunSoulReset.cs'
$own = Join-Path $src 'Gameplay\Combat\EtgMultiplayerGunSoulResetOwnershipCore.cs'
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
function TokenHash($node) {
    $s = ($node.DescendantTokens() | ForEach-Object { $_.Text }) -join ' '
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($s)))
}
function Check-Sites($node,[string]$where,[hashtable]$counts) {
    foreach ($token in $node.DescendantTokens()) {
        $name = $token.ValueText
        if ($name -cnotin 'networkGunSoulBonfire','GunSoulBonfireHandleCore','gunSoulBonfireHandle') { continue }
        if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) {continue}
        $n=$token.Parent; $class=''; $method=''
        while ($null -ne $n) {
            if (!$method -and $n -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { $method=$n.Identifier.ValueText }
            if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) { $class=$n.Identifier.ValueText; break }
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
            'GunSoulResetOwnershipCore/ClearGunSoulReset/Clear'=$own
            'GunSoulResetOwnershipCore/GunSoulResetTarget/Current'=$own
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
$tail=($clear.Body.Statements | ForEach-Object { $_.ToString() }) -join '|'
Must ($tail.EndsWith('gunSoulReset = null;|plugin.localGunSoulWaiting = false;|plugin.bonfireRecovery.ForgetObservation();|plugin.gunSoulBonfireHandle.Clear();|plugin.bonfireRecovery.DiscardNotification();|plugin.gunSoulBonfireReceipts.Clear();|plugin.gunSoulVisitedRooms.Clear();|plugin.bonfireRecovery.ResetSequence();|gunSoulCompletedSequence = plugin.gunSoulSequence = 0;')) 'Cleanup order'
Must ((TokenHash (Named $R $meth 'InstallGunSoulResetHooks')) -ceq 'B86B77C3042AA0B833FE21F35A15DE2382AE25070F5A1A7557C1828BA41761EF') 'Harmony hook contract changed'
Must ((TokenHash $post) -ceq 'A8FEC8A3FE3D8F3357EBF6F7314C632DC4757323BBB4D91F0CB3E7628AD628F9') 'Postfix guard changed'
$h=@'
using System; using System.Collections; using System.Collections.Generic; using System.Runtime.InteropServices;
namespace W12Room {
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
public static class GunSoulResetWire {public const byte BonfireMessage=0xF2,AckMessage=0xF1;}
public partial class EtgMultiplayerPlugin {
 const uint Magic=0x1af1358e; const byte ProtocolRevision=17;
 static EtgMultiplayerPlugin Instance; bool IsClient,sessionStarted=true,localGunSoulWaiting; uint gunSoulSequence;
 PeerHandle manualPeer=new PeerHandle(),sentPeer;byte[] sent;int sends;
 void StopCoroutine(IEnumerator r){} void ClearGunSoulWorldRecovery(){}
 void SendWorldPacket(byte[] b,PeerHandle p){sent=b;sentPeer=p;sends++;}
 readonly GunSoulBonfireRecoveryCore bonfireRecovery=new GunSoulBonfireRecoveryCore();
 readonly GunSoulResetOwnershipCore gunSoulResetOwnership=new GunSoulResetOwnershipCore();
 readonly Dictionary<int,uint> gunSoulBonfireReceipts=new Dictionary<int,uint>();readonly HashSet<RoomHandler> gunSoulVisitedRooms=new HashSet<RoomHandler>();
@BYTES@
@FIELD@
@CORE@
@RECOVERY@
@POST@
@HANDLE@
 class Plan { public bool running; public RoomHandler target; }
 class GunSoulResetOwnershipCore {
 public Plan gunSoulReset; IEnumerator gunSoulRoutine; uint gunSoulCompletedSequence;
@CLEAR@
@TARGET@
 }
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
 var plan=h.gunSoulResetOwnership.gunSoulReset=new Plan();C(GunSoulResetOwnershipCore.GunSoulResetTarget(d)==e,"not running");
 plan.running=true; C(GunSoulResetOwnershipCore.GunSoulResetTarget(d)==e && plan.target==e,"empty authority");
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
 c.gunSoulResetOwnership.gunSoulReset=new Plan{running=true};C(GunSoulResetOwnershipCore.GunSoulResetTarget(d)==null && d.reads==reads,"client no fallback");
 c.gunSoulResetOwnership.gunSoulReset.target=a;C(GunSoulResetOwnershipCore.GunSoulResetTarget(d)==a,"client target retained");
 h.Receive(0,1,a,a.area.basePosition,peer,false);h.Receive(1,1,null,a.area.basePosition,peer,false);h.Receive(1,1,a,b.area.basePosition,peer,false);
 C(h.gunSoulBonfireHandle.Current==b && h.gunSoulBonfireReceipts.Count==0,"invalid receipts");
 h.Receive(10,1,a,a.area.basePosition,peer,true);C(h.gunSoulBonfireHandle.Current==a && h.gunSoulBonfireReceipts[1]==10,"accepted");
 h.Receive(10,1,b,b.area.basePosition,peer,true);h.Receive(9,1,b,b.area.basePosition,peer,true);h.Receive(0x8000000a,1,b,b.area.basePosition,peer,true);
 C(h.gunSoulBonfireHandle.Current==a && h.gunSoulBonfireReceipts[1]==10,"duplicate, stale and half range");
 h.Receive(1,2,b,b.area.basePosition,peer,true);C(h.gunSoulBonfireHandle.Current==b && h.gunSoulBonfireReceipts[2]==1 && h.gunSoulBonfireReceipts[1]==10,"per-slot");
 h.Receive(0x7ffffff0,3,a,a.area.basePosition,peer,true);h.Receive(0xffffffe0,3,b,b.area.basePosition,peer,true);h.Receive(1,3,a,a.area.basePosition,peer,true);C(h.gunSoulBonfireHandle.Current==a && h.gunSoulBonfireReceipts[3]==1,"wrap accepts");
 h.Receive(0xfffffff0,3,b,b.area.basePosition,peer,true);C(h.gunSoulBonfireHandle.Current==a && h.gunSoulBonfireReceipts[3]==1,"old after wrap");
 Activate(c,other);C(c.bonfireRecovery.HasPending && c.bonfireRecovery.Sequence==2,"pending before reset");h.gunSoulResetOwnership.ClearGunSoulReset(h);
 C(h.gunSoulBonfireHandle.Current==null && h.gunSoulBonfireReceipts.Count==0 && c.bonfireRecovery.HasPending,"isolated reset");
 h.gunSoulResetOwnership.gunSoulReset=new Plan{running=true};Instance=h;C(GunSoulResetOwnershipCore.GunSoulResetTarget(d)==e,"post-clear fallback");
 Activate(h,other);C(h.gunSoulBonfireHandle.Current==b,"same fire after clear");h.Receive(1,1,a,a.area.basePosition,peer,true);C(h.gunSoulBonfireHandle.Current==a,"fresh receipt after clear");
 c.gunSoulResetOwnership.ClearGunSoulReset(c);C(!c.bonfireRecovery.HasPending && c.bonfireRecovery.Sequence==0 && h.gunSoulBonfireHandle.Current==a,"client reset");
 Activate(c,other);C(c.bonfireRecovery.HasPending && c.bonfireRecovery.Sequence==1 && c.gunSoulBonfireHandle.Current==null,"client same fire after reset");
 return checks;
 }
}}
'@
foreach ($entry in @{BYTES=$bytes;FIELD=$field.Parent.Parent;CORE=$core;RECOVERY=$recovery;POST=$post;HANDLE=$handle;CLEAR=$clear;TARGET=$target}.GetEnumerator()) {
    $h=$h.Replace("@$($entry.Key)@",$entry.Value.ToString())
}
Add-Type -TypeDefinition $h -CompilerOptions '/langversion:5','/nowarn:0414,0649' -ErrorAction Stop
$n=[W12Room.EtgMultiplayerPlugin]::Run()
Write-Output "PASS W12-02: all_src=$($files.Count) CSharp5; raw_fields=1 external_raw_reads/writes/ref/out=0 owner_sites=4 mutable_collection_escapes=0; negatives=$neg runtime_checks=$n; reset_order/Harmony/ACK/report/isolation=PASS"
