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
    'ReleaseProtection','ResetSession','Teardown','LinkError','ReopenMenuAfterLeave','Log','Text' |
    ForEach-Object { (Node $port $_).ToString() }
$hostParts=@('steamDirectory','admissionAttemptId','pendingLobbyRemovals','PendingLobbyRemoval') + $methods |
    ForEach-Object { (Node $plugin $_).ToString() }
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
 internal static class Time { public static float unscaledTime; }
 internal class GameManager {public static bool HasInstance {get{return false;}} public static GameManager Instance{get{return null;}} public bool IsPaused{get{return false;}} public void ForceUnpause(){} public void LoadMainMenu(){}}
 public struct PeerHandle { public int id; public bool IsValid { get{return id!=0;} } public bool Equals(PeerHandle b){ return id==b.id; } }
 public partial class EtgMultiplayerPlugin {
  const byte MsgLobbyKick=0xAB,MsgHello=9,MsgReject=10,ProtocolRevision=61;
  bool IsClient,hosting=true; uint lobbyEpoch=345; PeerHandle manualPeer;
  class Admission { public Guid AdmissionAttemptId; public void RequestMenuReopenAfterLeave(){} }
  Admission sessionAdmission=new Admission();
  class Connection { public void SetLinkError(string s){} } Connection connectionState=new Connection();
  static string MenuText(string a,string b){return a;} void LogBoth(string s){}
  void ReleaseRecoveryProtection(){events.Add("release");} void ResetLocalSessionState(){events.Add("reset");} void SteamSessionTeardown(string s){events.Add("teardown");}
  bool IsSteamPeerHandle(PeerHandle p){return p.id>0;} string SteamIdOfPeer(PeerHandle p){return "s"+p.id;}
  readonly List<string> events=new List<string>(); byte[] last;
  void ForgetSteamPeerRecord(string id){if(SteamRemovalPending(id)) throw new Exception("release before removal");events.Add("forget"+id);}
  void SendTo(byte[] p,PeerHandle h){ last=p;events.Add("send"+h.id); }
  static void WritePacketHeader(byte[] p,byte type,byte slot,Vector3 pos,byte flags,byte x,byte y){p[4]=type;p[6]=flags;}
  static Guid ReadParticipantId(byte[] p,int i){byte[] b=new byte[16];Array.Copy(p,i,b,0,16);return new Guid(b);}
  static PeerHandle H(int i){return new PeerHandle{id=i};}
  static void Check(bool ok,string m){if(!ok)throw new Exception(m);}
  static byte[] Ack(Guid attempt,int offset){byte[] p=new byte[offset+40];p[offset+4]=MsgLobbyKick;p[offset+6]=1;Array.Copy(attempt.ToByteArray(),0,p,offset+24,16);return p;}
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
  }
  ADAPTER_HERE
 }
 DOMAIN_HERE
}
'@
$projection=$probe.Replace('ADAPTER_HERE',$adapter).Replace('DOMAIN_HERE',$domain)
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
