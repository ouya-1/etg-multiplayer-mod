#requires -Version 7.0
# Compile the production owner, explicit port, join pool and obsolete-lobby cleanup together.
$ErrorActionPreference='Stop'
$dir=Join-Path $PSScriptRoot '../../../src/Networking'
function Source($f){[IO.File]::ReadAllText((Join-Path $dir ("EtgMultiplayerSteam"+$f+".cs")))}
function Ast($text){[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()}
$bridge=(Ast (Source 'Bridge')).Members[0].Members | Where-Object {$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'}
$state=$bridge.Members | Where-Object {$_.Identifier.ValueText -ceq 'SteamBridgeState'}
$holder=$state.Members | Where-Object {$_.Declaration.Variables.Identifier.ValueText -in 'membershipRecovery','membershipRecoveryPort'}
$members=$bridge.Members | Where-Object {$_.Identifier.ValueText -in 'SteamLobbyCalls','SteamMembershipRecoveryPort','SteamMembershipRecoveryPortAdapter','CancelSteamMembershipRecovery','BeginSteamMembershipRecovery','TickSteamMembershipRecovery','TickSteamReconnect','CancelPendingSteamConnection' -or $_.Declaration.Variables.Identifier.ValueText -contains 'steamPendingJoins'}
$cleanup=(Ast (Source 'Directory')).DescendantNodes() | Where-Object {$_.Kind() -eq 'MethodDeclaration' -and $_.Identifier.ValueText -ceq 'ReleaseStaleSteamLobby'}
$chat=$bridge.Members | Where-Object {$_.Identifier.ValueText -ceq 'OnSteamLobbyChatUpdate'}
$publication=@($chat.DescendantNodes() | Where-Object {$_.Kind() -eq 'IfStatement' -and $_.Statement.ToString().Contains('SetSteamRoomJoinable(')})
$departure=$chat.DescendantNodes() | Where-Object {$_.Kind() -eq 'IfStatement' -and $_.Condition.ToString() -eq 'left && IsClient && changed == OwnSteamId()'}
if($publication.Count -ne 1){throw 'missing lobby departure publication'}
$recovery=Source 'Recovery'
if($recovery -match 'partial class EtgMultiplayerPlugin' -or !$holder -or !$cleanup){throw 'missing recovery ownership / projection'}
$cs="using System.Collections.Generic;using System.Globalization;" + $recovery + @'
namespace UnityEngine { public static class Time { public static float unscaledTime,realtimeSinceStartup; } }
namespace Steamworks {
 public struct CSteamID { public ulong m_SteamID;public CSteamID(ulong v){m_SteamID=v;}
 public static bool operator ==(CSteamID a,CSteamID b){return a.m_SteamID==b.m_SteamID;}
 public static bool operator !=(CSteamID a,CSteamID b){return !(a==b);}
 public override bool Equals(object x){return x is CSteamID && this==(CSteamID)x;}
 public override int GetHashCode(){return m_SteamID.GetHashCode();}}
 public enum EChatRoomEnterResponse { k_EChatRoomEnterResponseSuccess=1 }
 public struct LobbyEnter_t {public ulong m_ulSteamIDLobby;public uint m_EChatRoomEnterResponse;}
 public enum SteamAPICall_t { Invalid, OK }
 public static class SteamMatchmaking {
  public static int requests,joins; public static ulong owner=3;public static bool member=true;public static List<ulong> leaves=new List<ulong>();
  public static string reserved="76561198000000002";
  public static void RequestLobbyData(CSteamID x){requests++;}public static string GetLobbyData(CSteamID x,string k){return k=="etgm_phase"?"in_run":k=="etgm_rejoin"?reserved:"room";}
  public static CSteamID GetLobbyOwner(CSteamID x){return new CSteamID(owner);}
  public static SteamAPICall_t JoinLobby(CSteamID x){joins++;return SteamAPICall_t.OK;}public static void LeaveLobby(CSteamID x){leaves.Add(x.m_SteamID);}
 }
 public sealed class CallResult<T>{
  public static List<CallResult<T>> pending=new List<CallResult<T>>(); Action<T,bool> on;
  public static CallResult<T> Create(Action<T,bool> cb){return new CallResult<T>{on=cb};}
  public void Set(SteamAPICall_t c){pending.Add(this);}public void Cancel(){pending.Remove(this);}
  public static void Fire(T v,bool io){if(pending.Count==0)throw new Exception("No native completion pending");var c=pending[0];pending.RemoveAt(0);c.on(v,io);}
 }
}
namespace EtgMultiplayer{
 enum SteamLobbyPhase { Suspended, Reconnecting }
 enum SteamBackendKind { Sockets }
 internal class SteamLobbySession {public const int MaxClients=3,Capacity=4;public SteamLobbyPhase Phase=SteamLobbyPhase.Reconnecting;public bool ReconnectDue(double now){return now>=due;}public void NoteReconnectEstablished(){}
  public double due; public void NoteSessionFailure(string reason){Phase=SteamLobbyPhase.Suspended;}
  public int OperationGeneration,retries;public int ReconnectAttempts{get{return retries;}}public string HostSteamId="3",CurrentLobbyId="10";public double lastRetry;public bool available=true;
  public bool BeginReconnect(double now,out double delay){retries++;lastRetry=now;delay=1;due=now+delay;Phase=SteamLobbyPhase.Reconnecting;return available;} }
 class SteamLobbyMetadata {internal const string Key="metadata";public string HostSteamId="3";public bool Joinable=false;
  public static bool TryParse(string text,out SteamLobbyMetadata meta,out string error){meta=new SteamLobbyMetadata();error="";return text=="room";} }
 public partial class EtgMultiplayerPlugin
'@ + "{private sealed class SteamBridgeState { $($holder -join [Environment]::NewLine) } readonly SteamBridgeState steamBridgeState=new SteamBridgeState();" + ($members -join [Environment]::NewLine) + $cleanup.ToString().Replace("port.LobbyId","steamLobbyId").Replace("port.Lobby","steamLobby").Replace("port.Log(","LogBoth(") + @'
 SteamLobbySession steamLobby=new SteamLobbySession(); CSteamID steamLobbyId=new CSteamID(10);bool IsClient=true,auth=true,retained=true,stale;
 bool member { set { SteamMatchmaking.member=value; } }
 int notes,exhausted;static string effects="";
 sealed class Disposition{public string error;public void RecordError(string s){error=s;}public void ClearError(){effects+="C";}}
 sealed class Visibility{public void InvalidateMembership(){effects+="I";}}
 sealed class Hello{public void RequestImmediateHello(){effects+="H";}}
 Disposition steamRoomDisposition=new Disposition();Visibility steamDirectoryVisibility=new Visibility();Hello runIdentityHello=new Hello();
 void RefreshSteamRoster(){effects+="R";}void LogBoth(string s){effects+="L";}
 bool ValidateSteamRoomAuthority(CSteamID t,string data,out bool recovering){recovering=retained;return auth;}
 static bool IsActualSteamMember(CSteamID t,string id){return SteamMatchmaking.member;}static string OwnSteamId(){return "76561198000000002";}
 bool IsActualSteamMember(string id){return SteamMatchmaking.member && (id==OwnSteamId() || SteamMatchmaking.owner==3);}
 void RefreshSteamMembership(){}bool SteamIsHostSide(){return !IsClient;}void LeaveLegacyPublicRoom(){throw new Exception("legacy");}
 int publications,lobbyStage=0,lobbyHoldMask=0,publishedHolds;bool sessionStarted=false,lobbyReturning=false;
 void SetSteamRoomJoinable(bool open,string phase){if(!open||phase!="lobby")throw new Exception("wrong publication");publications++;publishedHolds=lobbyHoldMask;}
 int seats=3;int OccupiedRunSeats(){return seats;}
 void MembershipChanged(bool left,string changed,bool entered=false){
'@ + $publication[0].ToString() + $departure.ToString() + @'
 }
 SteamBackendKind SelectedSteamBackendKind(){return SteamBackendKind.Sockets;}
 class Flow { public bool Accept(CSteamID id,out string error){throw new Exception("legacy");} }
 Flow steamTransport=new Flow();int connects;
 SteamConnectFlow steamSocketsFlow=new SteamConnectFlow(10);long steamSocketsAttempt;
 class Sockets { public int closed;public void Close(PeerHandle peer,DisconnectReason reason){if(peer.id!=7||reason!=DisconnectReason.LocalClose)throw new Exception("wrong close");closed++;} }
 Sockets steamSocketsTransport=new Sockets();
 bool StartSteamClientConnect(ulong id,bool recovery){connects++;return true;}
 static string MenuText(string a,string b){return a;}void NoteSteamCallback(string s,bool v){stale=v;notes++;}
 void LeaveSteamLobby(string why){if(why!="membership-recovery-exhausted")throw new Exception(why);exhausted++;}
 static int n;static void Check(bool ok,string why){if(!ok)throw new Exception(why);n++;}
 static void Fire(ulong id,uint status,bool io){CallResult<LobbyEnter_t>.Fire(new LobbyEnter_t{m_ulSteamIDLobby=id,m_EChatRoomEnterResponse=status},io);}
 public static int Verify(){
  var host=new EtgMultiplayerPlugin{IsClient=false};
  host.MembershipChanged(true,"other");Check(host.publications==1,"leave before hold must republish the lobby");
  host.lobbyHoldMask=2;host.MembershipChanged(true,"other");Check(host.publications==2&&host.publishedHolds==2,"leave after hold must republish the lobby");
  host.MembershipChanged(false,"other",true);host.MembershipChanged(true,OwnSteamId());
  Check(host.publications==2,"no republish for ordinary entry or self");
  host.seats=4;host.MembershipChanged(false,"other",true);
  Check(host.publications==3&&host.publishedHolds==2,"full lobby must recheck SDK access on seat return");
  host.lobbyStage=1;host.MembershipChanged(true,"other");host.MembershipChanged(false,"other",true);host.lobbyStage=0;
  host.lobbyReturning=true;host.MembershipChanged(true,"other");host.lobbyReturning=false;
  host.sessionStarted=true;host.MembershipChanged(true,"other");
  Check(host.publications==3,"no re-open on countdown, return or run");
  var p=new EtgMultiplayerPlugin();Time.unscaledTime=20;Time.realtimeSinceStartup=87;
  string error;SteamConnectFlow.AttemptRecord completed;
  var waiting=new EtgMultiplayerPlugin();waiting.steamLobby.retries=5;
  waiting.steamSocketsAttempt=waiting.steamSocketsFlow.Begin(3,1,true,out error);
  Check(waiting.steamSocketsFlow.RecordPeer(waiting.steamSocketsAttempt,new PeerHandle{id=7},87,out error),"fifth attempt pending");
  waiting.MembershipChanged(true,OwnSteamId());waiting.TickSteamReconnect(0);
  Check(!waiting.steamSocketsFlow.HasActiveAttempt&&waiting.steamSocketsTransport.closed==1&&waiting.steamLobby.retries==6
    &&!waiting.steamLobby.ReconnectDue(87)&&waiting.connects==0,"old socket can consume the last backoff");
  effects="";
  p.steamSocketsAttempt=p.steamSocketsFlow.Begin(3,1,true,out error);
  Check(p.steamSocketsFlow.RecordPeer(p.steamSocketsAttempt,new PeerHandle{id=7},87,out error),"pending socket");
  p.TickSteamReconnect(0);Check(p.steamSocketsFlow.HasActiveAttempt&&p.connects==0&&p.steamSocketsTransport.closed==0,"intact membership keeps the current attempt");
  p.member=false;SteamMatchmaking.owner=0;
  p.TickSteamReconnect(0);p.TickSteamReconnect(0);Check(SteamMatchmaking.joins==1&&p.steamPendingJoins.Count==1&&p.steamLobby.retries==0,"off-lobby client must request membership before seeing host");
  Check(p.steamSocketsTransport.closed==1&&!p.steamSocketsFlow.CompleteOnce(p.steamSocketsAttempt,out completed,out error),"old socket cannot bind during membership recovery");
  p.member=true;SteamMatchmaking.owner=3;p.TickSteamReconnect(0);Check(p.connects==0,"roster cannot substitute for LobbyEnter");
  Time.unscaledTime=29.999f;p.TickSteamMembershipRecovery();Check(p.steamLobby.retries==0,"before 10s");
  Time.unscaledTime=30;p.TickSteamMembershipRecovery();Check(p.steamLobby.retries==1&&p.steamLobby.lastRetry==87&&p.steamPendingJoins.Count==1,"inclusive 10s leaves native callback alive");
  p.TickSteamMembershipRecovery();Check(p.steamLobby.retries==1,"timeout once");
  Fire(10,1,false);p.TickSteamReconnect(0);Check(p.stale&&p.connects==0&&p.steamPendingJoins.Count==0,"old callback cannot advance backoff");
  Time.realtimeSinceStartup=88;p.TickSteamReconnect(0);Check(p.connects==0&&effects==""&&p.steamPendingJoins.Count==1,"late same-room entry cannot resume without fresh confirmation");
  for(int i=1;i<4;i++){p.CancelSteamMembershipRecovery();p.BeginSteamMembershipRecovery();Check(p.steamPendingJoins.Count==i+1,"pending "+(i+1));}
  p.CancelSteamMembershipRecovery();p.BeginSteamMembershipRecovery();Check(SteamMatchmaking.joins==5&&p.steamLobby.retries==2&&SteamMatchmaking.requests==5,"shared pool at four");
  p.steamLobbyId=new CSteamID(11);p.steamLobby.CurrentLobbyId="12";
  Fire(10,1,false);Check(p.stale&&SteamMatchmaking.leaves.Count==1&&SteamMatchmaking.leaves[0]==10&&effects=="","late success releases obsolete lobby only");
  Fire(11,1,false);Fire(12,1,false);Fire(0,1,false);Check(SteamMatchmaking.leaves.Count==1&&effects==""&&p.notes==5,"never leave retained/current/zero");
  p.BeginSteamMembershipRecovery();p.steamLobby.OperationGeneration++;Fire(11,1,false);Check(p.stale&&effects=="","generation fence");p.CancelSteamMembershipRecovery();
  p.BeginSteamMembershipRecovery();p.IsClient=false;Fire(11,1,false);Check(p.stale&&effects=="","role fence");p.CancelSteamMembershipRecovery();p.IsClient=true;
  p.BeginSteamMembershipRecovery();p.steamLobby=new SteamLobbySession();Fire(11,1,false);Check(p.stale&&effects=="","session fence");p.CancelSteamMembershipRecovery();
  p.BeginSteamMembershipRecovery();p.steamLobbyId=new CSteamID(13);Fire(11,1,false);Check(p.stale&&effects=="","target fence");p.CancelSteamMembershipRecovery();
  p.BeginSteamMembershipRecovery();p.member=false;Fire(13,1,false);Check(!p.stale&&p.steamLobby.retries==1&&effects=="","must be actual native member");p.member=true;
  p.BeginSteamMembershipRecovery();SteamMatchmaking.owner=7;Fire(13,1,false);Check(p.steamLobby.retries==2&&effects=="","host changed before callback");SteamMatchmaking.owner=3;
  p.BeginSteamMembershipRecovery();Fire(13,2,false);p.BeginSteamMembershipRecovery();Fire(13,1,true);p.BeginSteamMembershipRecovery();Fire(14,1,false);
  Check(p.steamLobby.retries==5&&effects=="","response/io/wrong lobby refused");
  p.BeginSteamMembershipRecovery();Fire(13,1,false);Check(!p.stale&&effects=="IRCHL"&&p.steamPendingJoins.Count==0,"valid recovery effects and order");
  Time.realtimeSinceStartup=89;p.TickSteamReconnect(0);Check(p.connects==1,"verified lobby resumes original connection");
  effects="";p.auth=false;p.BeginSteamMembershipRecovery();Fire(13,1,false);Check(p.steamLobby.retries==6&&effects=="","invalid authority cannot resume");
  p.auth=true;p.retained=false;int leaves=SteamMatchmaking.leaves.Count;
  p.BeginSteamMembershipRecovery();Fire(13,1,false);Check(p.steamLobby.retries==7&&effects==""&&SteamMatchmaking.leaves.Count==leaves+1&&SteamMatchmaking.leaves[leaves]==13,"newcomer permission cannot replace a lost reservation");
  p.retained=true;p.BeginSteamMembershipRecovery();Time.unscaledTime+=10;Fire(13,1,false);p.TickSteamMembershipRecovery();
  Check(p.stale&&p.steamLobby.retries==8&&p.steamBridgeState.membershipRecovery.RequiresConfirmation&&effects=="","callback at deadline before tick still expires once");
  SteamMatchmaking.reserved="76561198000000003";p.steamLobby.available=false;p.BeginSteamMembershipRecovery();Check(p.exhausted==1&&p.steamPendingJoins.Count==0&&p.steamRoomDisposition.error.StartsWith("Could not recover"),"missing reservation and retry exhaustion");
  return n;
 }
}
internal struct PeerHandle { public int id; }
internal enum DisconnectReason { LocalClose }
}
'@
$cs += (Ast (Source 'ConnectFlow')).Members[0].ToFullString()
$cs += (Ast (Source 'RejoinRules')).Members[0].ToFullString()
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $cs
$count=[EtgMultiplayer.EtgMultiplayerPlugin]::Verify()
"PASS W9-03 C#5 recovery+native adapters checks=$count/$count; simulated clock/SDK only"
