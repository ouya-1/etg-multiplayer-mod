#requires -Version 7.0
# Compile the production owner, explicit port, join pool and obsolete-lobby cleanup together.
$ErrorActionPreference='Stop'
$dir=Join-Path $PSScriptRoot '../../../src/Networking'
function Source($f){[IO.File]::ReadAllText((Join-Path $dir ("EtgMultiplayerSteam"+$f+".cs")))}
function Ast($text){[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()}
$bridge=(Ast (Source 'Bridge')).Members[0].Members | Where-Object {$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'}
$state=$bridge.Members | Where-Object {$_.Identifier.ValueText -ceq 'SteamBridgeState'}
$holder=$state.Members | Where-Object {$_.Declaration.Variables.Identifier.ValueText -in 'membershipRecovery','membershipRecoveryPort'}
$members=$bridge.Members | Where-Object {$_.Identifier.ValueText -in 'SteamLobbyCalls','SteamMembershipRecoveryPort','SteamMembershipRecoveryPortAdapter','CancelSteamMembershipRecovery','BeginSteamMembershipRecovery','TickSteamMembershipRecovery' -or $_.Declaration.Variables.Identifier.ValueText -contains 'steamPendingJoins'}
$cleanup=(Ast (Source 'Directory')).DescendantNodes() | Where-Object {$_.Kind() -eq 'MethodDeclaration' -and $_.Identifier.ValueText -ceq 'ReleaseStaleSteamLobby'}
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
  public static void RequestLobbyData(CSteamID x){requests++;}public static string GetLobbyData(CSteamID x,string k){return "room";}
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
 internal class SteamLobbySession {public int OperationGeneration,retries;public string HostSteamId="3",CurrentLobbyId="10";public double lastRetry;public bool available=true;
  public bool BeginReconnect(double now,out double delay){retries++;lastRetry=now;delay=1;return available;} }
 static class SteamLobbyMetadata {internal const string Key="metadata";}
 public partial class EtgMultiplayerPlugin
'@ + "{private sealed class SteamBridgeState { $($holder -join [Environment]::NewLine) } readonly SteamBridgeState steamBridgeState=new SteamBridgeState();" + ($members -join [Environment]::NewLine) + $cleanup.ToString().Replace("port.LobbyId","steamLobbyId").Replace("port.Lobby","steamLobby").Replace("port.Log(","LogBoth(") + @'
 SteamLobbySession steamLobby=new SteamLobbySession(); CSteamID steamLobbyId=new CSteamID(10);bool IsClient=true,auth=true,stale;
 bool member { set { SteamMatchmaking.member=value; } }
 int notes,exhausted;static string effects="";
 sealed class Disposition{public string error;public void RecordError(string s){error=s;}public void ClearError(){effects+="C";}}
 sealed class Visibility{public void InvalidateMembership(){effects+="I";}}
 sealed class Hello{public void RequestImmediateHello(){effects+="H";}}
 Disposition steamRoomDisposition=new Disposition();Visibility steamDirectoryVisibility=new Visibility();Hello runIdentityHello=new Hello();
 void RefreshSteamRoster(){effects+="R";}void LogBoth(string s){effects+="L";}
 bool ValidateSteamRoomAuthority(CSteamID t,string data,out bool recovering){recovering=false;return auth;}
 static bool IsActualSteamMember(CSteamID t,string id){return SteamMatchmaking.member;}static string OwnSteamId(){return "self";}
 static string MenuText(string a,string b){return a;}void NoteSteamCallback(string s,bool v){stale=v;notes++;}
 void LeaveSteamLobby(string why){if(why!="membership-recovery-exhausted")throw new Exception(why);exhausted++;}
 static int n;static void Check(bool ok,string why){if(!ok)throw new Exception(why);n++;}
 static void Fire(ulong id,uint status,bool io){CallResult<LobbyEnter_t>.Fire(new LobbyEnter_t{m_ulSteamIDLobby=id,m_EChatRoomEnterResponse=status},io);}
 public static int Verify(){
  var p=new EtgMultiplayerPlugin();Time.unscaledTime=20;Time.realtimeSinceStartup=87;
  p.BeginSteamMembershipRecovery();p.BeginSteamMembershipRecovery();Check(SteamMatchmaking.joins==1&&p.steamPendingJoins.Count==1,"one active slot");
  Time.unscaledTime=29.999f;p.TickSteamMembershipRecovery();Check(p.steamLobby.retries==0,"before 10s");
  Time.unscaledTime=30;p.TickSteamMembershipRecovery();Check(p.steamLobby.retries==1&&p.steamLobby.lastRetry==87&&p.steamPendingJoins.Count==1,"inclusive 10s leaves native callback alive");
  p.TickSteamMembershipRecovery();Check(p.steamLobby.retries==1,"timeout once");
  for(int i=1;i<4;i++){p.BeginSteamMembershipRecovery();p.CancelSteamMembershipRecovery();Check(p.steamPendingJoins.Count==i+1,"pending "+(i+1));}
  p.BeginSteamMembershipRecovery();Check(SteamMatchmaking.joins==4&&p.steamLobby.retries==2&&SteamMatchmaking.requests==4,"shared pool at four");
  p.steamLobbyId=new CSteamID(11);p.steamLobby.CurrentLobbyId="12";
  Fire(10,1,false);Check(p.stale&&SteamMatchmaking.leaves.Count==1&&SteamMatchmaking.leaves[0]==10&&effects=="","late success releases obsolete lobby only");
  Fire(11,1,false);Fire(12,1,false);Fire(0,1,false);Check(SteamMatchmaking.leaves.Count==1&&effects==""&&p.notes==4,"never leave retained/current/zero");
  p.BeginSteamMembershipRecovery();p.steamLobby.OperationGeneration++;Fire(11,1,false);Check(p.stale&&effects=="","generation fence");p.CancelSteamMembershipRecovery();
  p.BeginSteamMembershipRecovery();p.IsClient=false;Fire(11,1,false);Check(p.stale&&effects=="","role fence");p.CancelSteamMembershipRecovery();p.IsClient=true;
  p.BeginSteamMembershipRecovery();p.steamLobby=new SteamLobbySession();Fire(11,1,false);Check(p.stale&&effects=="","session fence");p.CancelSteamMembershipRecovery();
  p.BeginSteamMembershipRecovery();p.steamLobbyId=new CSteamID(13);Fire(11,1,false);Check(p.stale&&effects=="","target fence");p.CancelSteamMembershipRecovery();
  p.BeginSteamMembershipRecovery();p.member=false;Fire(13,1,false);Check(!p.stale&&p.steamLobby.retries==1&&effects=="","must be actual native member");p.member=true;
  p.BeginSteamMembershipRecovery();SteamMatchmaking.owner=7;Fire(13,1,false);Check(p.steamLobby.retries==2&&effects=="","host changed before callback");SteamMatchmaking.owner=3;
  p.BeginSteamMembershipRecovery();Fire(13,2,false);p.BeginSteamMembershipRecovery();Fire(13,1,true);p.BeginSteamMembershipRecovery();Fire(14,1,false);
  Check(p.steamLobby.retries==5&&effects=="","response/io/wrong lobby refused");
  p.BeginSteamMembershipRecovery();Fire(13,1,false);Check(!p.stale&&effects=="IRCHL"&&p.steamPendingJoins.Count==0,"valid recovery effects and order");
  p.auth=false;p.steamLobby.available=false;p.BeginSteamMembershipRecovery();Check(p.exhausted==1&&p.steamPendingJoins.Count==0&&p.steamRoomDisposition.error.StartsWith("Could not recover"),"authority and retry exhaustion");
  return n;
 }
}}
'@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $cs
$count=[EtgMultiplayer.EtgMultiplayerPlugin]::Verify()
"PASS W9-03 C#5 recovery+native adapters checks=$count/$count; simulated clock/SDK only"
