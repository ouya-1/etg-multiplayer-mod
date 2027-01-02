$ErrorActionPreference='Stop'
$root=([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$service=Get-Content -Raw (Join-Path $root 'src/Session/EtgMultiplayerLobbyRemoval.cs')
if ($service -match 'partial\s+class\s+EtgMultiplayerPlugin') {throw 'Exit file still a plugin partial'}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Unit([string]$path) {
    $source=Get-Content -Raw (Join-Path $root $path)
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$options)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "C#5 source: $path" }
    $tree.GetRoot().Members[0]
}
function Node($parent,[string]$name) {
    $matches=@($parent.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($matches.Count -ne 1) { throw "Expected one $name in $($parent.Identifier), got $($matches.Count)" }
    $matches[0]
}
$directory=Node (Unit 'src/Networking/EtgMultiplayerSteamDirectory.cs') SteamDirectoryCoordinator
$plugin=Node (Unit 'src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerBossRush.cs') EtgMultiplayerPlugin
$port=Node $plugin SteamDirectoryHost
$methods='QueueLobbyRemoval','SteamRemovalPending','HasPendingLobbyRemovalForHandle','FinishLobbyRemoval',
    'ClearLobbyRemovals','TickLobbyRemovals','HandleRemovedPeerPacket','AcceptLobbyRemoval'
# Compile the current production service and its host-port methods, excluding unrelated Steam discovery.
$coordinator=@('port','SteamDirectoryCoordinator','LobbyRemovalPort','RejectReasonRemoved',
    'pendingLobbyRemovals','BuildLobbyRemoval') + $methods | ForEach-Object { (Node $directory $_).ToString() }
$hostPort='owner','SteamDirectoryHost','Hosting','Client','Kick','Hello','Reject','Protocol','Epoch',
    'Attempt','ManualPeer','WriteRemovalHeader','IsSteamPeer','PeerSteamId','Send','Forget','ReadId',
    'CloseRemovedPeer','ExitAfterRemoval','ReleaseProtection','ResetSession','Teardown','LinkError','ReopenMenuAfterLeave','Log','Text' |
    ForEach-Object { (Node $port $_).ToString() }
$hostParts=@('steamDirectory','admissionAttemptId','pendingLobbyRemovals','PendingLobbyRemoval') + $methods |
    ForEach-Object { (Node $plugin $_).ToString() }
$lobby=Node (Unit 'src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerLobby.cs') EtgMultiplayerPlugin
$hostParts+= 'KickTarget','FindKickTarget','RemoveLobbyMember','AcceptLobbyKick' | ForEach-Object { (Node $lobby $_).ToString() }
$session=Node (Unit 'src/Session/EtgMultiplayerSession.cs') EtgMultiplayerPlugin
$hostRoute=(Node $session RouteHostSession).Body.Statements
$hello=($hostRoute | Where-Object { [string]$_.Condition -ceq 'type == MsgHello' }).ToString()
$source=(Node $session RouteClientSession).Body.Statements[0]
$sourceGate=$source.Condition.ToString()
$ui=Node (Unit 'src/Presentation/EtgMultiplayerModPresentationUi.cs') NetworkPresentationUi
$actions='pendingKick','DrawMemberActions','CancelMemberKick' | ForEach-Object { (Node $ui $_).ToString() }
$constructor=Node $plugin EtgMultiplayerPlugin
$init=@($constructor.Body.Statements | Where-Object {
    $_.Expression.Left.ToString() -cin 'steamDirectory','pendingLobbyRemovals'
})
if ($init.Count -ne 2) { throw 'Missing real per-instance removal wiring' }
$hostParts+= "public EtgMultiplayerPlugin() { $($init -join [Environment]::NewLine) }"
$hostParts+= "internal struct SteamDirectoryHost { $($hostPort -join [Environment]::NewLine) }"
$adapter=$hostParts -join [Environment]::NewLine
$domain="internal sealed class SteamDirectoryCoordinator { $($coordinator -join [Environment]::NewLine) }"
$session=Get-Content -Raw (Join-Path $root 'src/Session/EtgMultiplayerSession.cs')
if ($session -notmatch '(?s)void RouteHostSession\([^{}]*\)\s*\{\s*if \(HandleRemovedPeerPacket\(wireData, from, offset\)\) return;\s*if \(type == MsgIdentity\)') {throw 'Removal no longer precedes admission'}
$probe=@'
namespace UnityEngine {
 public struct Vector3 { public static Vector3 zero {get{return new Vector3();}} }
}
namespace EtgMultiplayer {
 using System; using System.Collections.Generic; using UnityEngine;
 internal static class Foyer { public static bool DoMainMenu=false; }
 internal static class Time { public static float unscaledTime; }
 internal class GameManager {public static bool HasInstance {get{return false;}} public static GameManager Instance{get{return null;}} public bool IsPaused{get{return false;}} public void ForceUnpause(){} public void LoadMainMenu(){}}
 public struct PeerHandle { public int id; public bool IsValid { get{return id!=0;} } public bool Equals(PeerHandle b){ return id==b.id; } }
 static class UiTheme {internal static object PanelDangerButton=null;}
 static class GUI {internal static class skin {internal static object button=null;}}
 static class GUILayout {
    internal static bool Chinese;
    internal static string Click;
    internal static List<string> Labels=new List<string>();
    internal static object Width(int size){return null;}
    internal static object Height(int size){return null;}
    internal static void BeginHorizontal(){}
    internal static void EndHorizontal(){}
    internal static void Label(string label){Labels.Add(label);}
    internal static bool Button(string text,params object[] options){
        if(Click!=text)return false;
        Click=null;
        return true;
    }
 }
 class Panel {
    ACTIONS_HERE
    internal void Draw(EtgMultiplayerPlugin.NetworkUiHost host,string click){
        GUILayout.Click=click;GUILayout.Labels.Clear();DrawMemberActions(host);
    }
 }
 public partial class EtgMultiplayerPlugin {
  const byte MsgLobbyKick=0xAB,MsgHello=9,MsgReject=10,ProtocolRevision=61;
  bool IsClient,hosting=true; uint lobbyEpoch=345; PeerHandle manualPeer;
  class Admission { public Guid AdmissionAttemptId; public void RequestMenuReopenAfterLeave(){} }
  Admission sessionAdmission=new Admission();
  class Connection { public void SetLinkError(string s){} } Connection connectionState=new Connection();
  static string MenuText(string a,string b){return a;} void LogBoth(string s){}
  void ReleaseRecoveryProtection(){events.Add("release");} void ResetLocalSessionState(){events.Add("reset");} void SteamSessionTeardown(string s){events.Add("teardown");}
  internal const int MaxPeers=3;
  internal struct NetworkUiHost {
      internal EtgMultiplayerPlugin owner;
      internal KickTarget KickCandidate(int slot){return owner.FindKickTarget(slot);}
      internal void KickMember(KickTarget target){owner.RemoveLobbyMember(target);}
      internal static string MenuText(string en,string cn){return GUILayout.Chinese?cn:en;}
  }
class Peer {public Guid participantId,admissionAttempt; public int assignedSlot; public bool contentVerified=true; public float lastRx=0;}
readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
readonly Dictionary<int,string> lobbyNames=new Dictionary<int,string>();
readonly HashSet<Guid> lobbyRemovedIdentities=new HashSet<Guid>();
readonly HashSet<string> lobbyRemovedSteamIds=new HashSet<string>();
Guid participantId=Guid.NewGuid(),wireSessionId=Guid.NewGuid();
uint sessionEpoch=3; bool leavingSession=false,lobbyReturning=false,sessionStarted,SteamHasLobby=true;
int lobbyStage,lobbyMembers=1; object networkMenu=null;
class Pending {
    internal string message;
    internal void Capture(Guid wire,uint epoch,PeerHandle h,Dictionary<PeerHandle,Peer> peers,string text){message=text;}
}
Pending pendingRemoteLeave=new Pending();
void CloseTeamRoom(string message,bool notify){events.Add(message);}
void CloseHostPeer(PeerHandle h,string reason){events.Add("close"+h.id);}
float EffectivePeerTimeout(Peer p){return 8f;}
string DisplayName(int slot){return "guest"+slot;}
class Wait {public int Slot; public void Clear(EtgMultiplayerPlugin p){Slot=0;}}
Wait reconnectWait=new Wait();
class Roster {
    public int revision;
    public void AnnounceOnNextTick(){revision++;}
    public void ReconcileMembers(int m){} public void RetainMembers(int m){}
}
Roster rosterAnnouncements=new Roster(),lobbyMembership=new Roster(),lobbyReadiness=new Roster();
void NoteLobbyEvent(string s){} int ConnectedLobbyMembers(){return 1;}
void SetSteamRoomJoinable(bool join,string stage){events.Add("joinable");}
void SendLobbyState(){events.Add("state");}
void RemovePeerAndRetire(PeerHandle h){peers.Remove(h);}
void DropConnection(PeerHandle h,Peer p,string reason){Check(!peers.ContainsKey(h) && HasPendingLobbyRemovalForHandle(h),"notify before drop");events.Add(reason);}
void ReleaseDepartedSeat(Peer p,string reason){events.Add("release"+p.assignedSlot);}
static Peer Guest(int slot){return new Peer{assignedSlot=slot,participantId=Guid.NewGuid(),admissionAttempt=Guid.NewGuid()};}
bool IsSteamPeerHandle(PeerHandle p){return p.id>0;} string SteamIdOfPeer(PeerHandle p){return "s"+p.id;}
  readonly List<string> events=new List<string>(); byte[] last;
  void ForgetSteamPeerRecord(string id){if(SteamRemovalPending(id)) throw new Exception("release before removal");events.Add("forget"+id);}
  void SendTo(byte[] p,PeerHandle h){ last=p;events.Add("send"+h.id); }
  static void WritePacketHeader(byte[] p,byte type,byte slot,Vector3 pos,byte flags,byte x,byte y){p[4]=type;p[6]=flags;}
  static Guid ReadParticipantId(byte[] p,int i){byte[] b=new byte[16];Array.Copy(p,i,b,0,16);return new Guid(b);}
  static PeerHandle H(int i){return new PeerHandle{id=i};}
  static void Check(bool ok,string m){if(!ok)throw new Exception(m);}
  static byte[] Ack(Guid attempt,int offset){byte[] p=new byte[offset+40];p[offset+4]=MsgLobbyKick;p[offset+6]=1;Array.Copy(attempt.ToByteArray(),0,p,offset+24,16);return p;}
  readonly Dictionary<PeerHandle,float> pendingInboundHandshakeAt=new Dictionary<PeerHandle,float>();
  void HandleSessionHello(byte[] data,PeerHandle handle){peers.Add(handle,Guest(1));}
  void ReceiveHello(byte[] data,PeerHandle from){
      byte type=data[4];
      if(HandleRemovedPeerPacket(data,from))return;
      HELLO_HERE
  }
  void ReceiveKick(byte[] data,PeerHandle from){
      if(SOURCE_HERE)return;
      AcceptLobbyKick(data);
  }
  static void PanelActions(){
    var h=new EtgMultiplayerPlugin();h.sessionStarted=true;
    var port=new NetworkUiHost{owner=h};var panel=new Panel();
    h.peers.Add(H(-2),Guest(2));h.peers.Add(H(7),Guest(3));
    panel.Draw(port,"Kick");panel.Draw(port,"Cancel");
    Check(GUILayout.Labels[0]=="Kick P3  guest2?" && h.events.Count==0,"F9 named cancel");
    panel.Draw(port,"Kick");panel.CancelMemberKick();panel.Draw(port,"Confirm");
    Check(h.events.Count==0,"closing panel cancels confirmation");
    panel.Draw(port,"Kick");h.peers[H(-2)]=Guest(2);panel.Draw(port,"Confirm");
    Check(h.events.Count==0,"new occupant ignores stale confirmation");
    GUILayout.Chinese=true;panel.Draw(port,"踢出");panel.Draw(port,"确认踢出");
    Check(GUILayout.Labels[0]=="踢出 P3  guest2?" && h.peers.Count==1 && h.peers.ContainsKey(H(7)),"F9 Chinese kick only selected member");
    GUILayout.Chinese=false;
  }
  static void HostKick(bool started){
    var h=new EtgMultiplayerPlugin();h.sessionStarted=started;
    Peer a=Guest(3),b=Guest(1);h.peers.Add(H(8),a);h.peers.Add(H(-7),b);
    h.lobbyNames.Add(3,"Alice");h.reconnectWait.Slot=3;
    var target=h.FindKickTarget(0,"s8");
    Check(target.Slot==3 && target.Name==(started?"guest3":"Alice"),"Steam name and seat independent of display order");
    Check(h.FindKickTarget(0).Slot==0 && h.FindKickTarget(0,"missing").Slot==0,"self or unbound card");
    b.contentVerified=false;
    Check(h.FindKickTarget(1).Slot==0 && h.FindKickTarget(0,"").Slot==0,"unverified member or empty Steam ID");
    b.contentVerified=true;b.lastRx=9f;
    Check(h.FindKickTarget(1).Slot==0,"timed out seat");b.lastRx=0;
    h.IsClient=true;h.RemoveLobbyMember(target);h.IsClient=false;
    h.hosting=false;h.RemoveLobbyMember(target);h.hosting=true;
    if(!started){h.lobbyStage=1;h.RemoveLobbyMember(target);h.lobbyStage=0;}
    h.peers[H(8)]=Guest(3);h.RemoveLobbyMember(target);h.peers[H(8)]=a;
    a.admissionAttempt=Guid.NewGuid();h.RemoveLobbyMember(target);
    Check(h.events.Count==0 && h.peers.Count==2,"wrong authority or stale confirmation");
    target=h.FindKickTarget(3);h.RemoveLobbyMember(target);h.RemoveLobbyMember(target);
    Check(h.peers.Count==1 && h.peers[H(-7)]==b && h.hosting && h.sessionStarted==started,"other member and host survive");
    Check(h.lobbyRemovedIdentities.SetEquals(new[]{a.participantId}) && h.lobbyRemovedSteamIds.SetEquals(new[]{"s8"}),"room exclusion");
    Check(string.Join(",",h.events.ToArray())=="send8,removed,release3"+(started?"":",joinable,state"),"seat retirement order");
    Check(h.reconnectWait.Slot==0 && h.rosterAnnouncements.revision==1,"resume and announce");
    h.RemoveLobbyMember(h.FindKickTarget(1));h.HandleRemovedPeerPacket(Ack(b.admissionAttempt,0),H(-7));
    Check(h.events.Contains("close-7") && !h.HasPendingLobbyRemovalForHandle(H(-7)),"UDP release after ack");
    h.QueueLobbyRemoval(b.participantId,b.admissionAttempt,H(-9),1,true);
    var hello=new byte[40];hello[4]=MsgHello;
    h.ReceiveHello(hello,H(-9));
    Check(h.peers[H(-9)].assignedSlot==1 && !h.HasPendingLobbyRemovalForHandle(H(-9)),"new admission retires old endpoint quarantine");
    h.HandleRemovedPeerPacket(Ack(b.admissionAttempt,0),H(-9));
    Check(!h.events.Contains("close-9"),"late ack cannot close new occupant");
}
public static void Run(){

   var p=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin();Guid a=Guid.NewGuid(),b=Guid.NewGuid(),t=Guid.NewGuid(),u=Guid.NewGuid();
   Time.unscaledTime=0;p.QueueLobbyRemoval(a,t,H(1),3,false);
   Check(p.events.Count==1 && p.last.Length==40 && p.last[4]==MsgLobbyKick && p.last[7]==ProtocolRevision && p.last[12]==3 && BitConverter.ToInt32(p.last,8)==345 && ReadParticipantId(p.last,24)==t,"initial packet");
   Check(!q.HasPendingLobbyRemovalForHandle(H(1)),"isolation");Time.unscaledTime=.499f;p.TickLobbyRemovals();Check(p.events.Count==1,"early resend");
   Time.unscaledTime=.5f;p.TickLobbyRemovals();Check(p.events.Count==2,"resend");
   p.QueueLobbyRemoval(b,u,H(1),2,false);Check(p.pendingLobbyRemovals.Count==1 && !p.pendingLobbyRemovals.ContainsKey(a) && !p.events.Contains("forgets1"),"reuse same connection");
   p.HandleRemovedPeerPacket(Ack(t,7),H(1),7);p.HandleRemovedPeerPacket(Ack(u,7),H(2),7);Check(p.pendingLobbyRemovals.ContainsKey(b),"stale ack");
   byte[] hello=new byte[40]; hello[4]=MsgHello;Check(!p.HandleRemovedPeerPacket(hello,H(1)),"hello admission");hello[4]=87;Check(p.HandleRemovedPeerPacket(hello,H(1)),"quarantine");
   p.QueueLobbyRemoval(b,u,H(1),2,true);Check(p.pendingLobbyRemovals[b].packet[4]==MsgReject,"upgrade reject");
   p.HandleRemovedPeerPacket(Ack(u,7),H(1),7);Check(!p.SteamRemovalPending("s1") && p.events[p.events.Count-1]=="forgets1","matching ack release");
   for(int i=1;i<=5;i++){Time.unscaledTime=i;p.QueueLobbyRemoval(Guid.NewGuid(),t,H(i),i,false);}
   Check(!p.HasPendingLobbyRemovalForHandle(H(1)) && p.pendingLobbyRemovals.Count==4,"four-cap eviction");
   Time.unscaledTime=32;p.TickLobbyRemovals();Check(!p.HasPendingLobbyRemovalForHandle(H(2)) && p.pendingLobbyRemovals.Count==3,"expiration");
   p.ClearLobbyRemovals();int n=p.events.Count;p.ClearLobbyRemovals();Check(n==p.events.Count && p.pendingLobbyRemovals.Count==0,"idempotent clear");
   q.IsClient=true;q.manualPeer=H(12);q.sessionAdmission.AdmissionAttemptId=t;q.AcceptLobbyRemoval(Ack(u,0));Check(q.events.Count==0,"stale client notice");
   q.AcceptLobbyRemoval(Ack(t,0));Check(string.Join(",",q.events.ToArray())=="send12,send12,send12,release,reset,teardown","client release order");
   HostKick(false); HostKick(true); PanelActions();
   q.events.Clear();Foyer.DoMainMenu=true;q.networkMenu=new object();q.AcceptLobbyRemoval(Ack(t,0));
   Check(q.events.Count==4 && q.events[3]=="You were removed by the room host.","main menu reason without reload");
   Foyer.DoMainMenu=false;q.events.Clear();q.sessionStarted=true;q.peers[q.manualPeer]=Guest(0);
   byte[] kick=Ack(t,0);q.AcceptLobbyKick(kick);Check(q.events.Count==0,"ignore ACK on client");
   kick[6]=0;q.ReceiveKick(kick,H(11));Check(q.events.Count==0,"only the configured host can remove a client");
   q.ReceiveKick(kick,H(12));
   Check(q.events.Count==3 && q.pendingRemoteLeave.message=="You were removed by the room host.","in-game kick queued for safe leave");
  }
  ADAPTER_HERE
 }
 DOMAIN_HERE
}
'@
$projection=$probe.Replace('HELLO_HERE',$hello).Replace('SOURCE_HERE',$sourceGate).Replace('ACTIONS_HERE',($actions -join [Environment]::NewLine)).Replace('ADAPTER_HERE',$adapter).Replace('DOMAIN_HERE',$domain)
Add-Type -TypeDefinition ($service+[Environment]::NewLine+$projection) -CompilerOptions '/langversion:5'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
$mutants=@(
 @('cap','Count >= 4','Count >= 5','four-cap eviction'),
 @('attempt','== pending.attempt','!= pending.attempt','stale ack'),
 @('retry','now < pending.nextSendAt','now <= pending.nextSendAt','resend'),
 @('forget','port.Entries.Remove(identity);','/* omit removal */','release before removal')
)
foreach ($m in $mutants) {
 if (($service.Split([string[]]@($m[1]),[StringSplitOptions]::None).Length-1) -ne 1) {throw "Bad mutant anchor $($m[0])"}
 $ns='W1305'+$m[0]
 $variant=($service.Replace($m[1],$m[2])+[Environment]::NewLine+$projection).Replace('namespace EtgMultiplayer','namespace '+$ns).Replace('EtgMultiplayer.',$ns+'.').Replace('UnityEngine',$ns+'UnityEngine')
 Add-Type -TypeDefinition $variant -CompilerOptions '/langversion:5'
 $failed=$false
 try { ([type]($ns+'.EtgMultiplayerPlugin'))::Run() } catch { if ($_.Exception.GetBaseException().Message -cne $m[3]) {throw}; $failed=$true }
 if (!$failed){throw "Mutation survived: $($m[0])"}
}
"PASS W13-05: real retry/ack state machine and adapter; 4-peer cap, admission order, release, isolation; 4/4 negative controls"
