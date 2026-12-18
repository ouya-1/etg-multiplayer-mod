$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Source([string]$p) { [IO.File]::ReadAllText((Join-Path $root $p)) }
$c=Source 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerRestart.cs'
$g=Source 'src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerGate.cs'
$f=Source 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoordinatedRestartFlagsCore.cs'
if($c -match 'partial class EtgMultiplayerPlugin|\.QuickRestart\(' -or $g -notmatch 'private const byte MsgRestartFoyer = FoyerRestartCoordinator.MsgRestartFoyer;' -or ([regex]::Matches($g,'\bgm\.QuickRestart\(')).Count -ne 2) {throw 'ownership or native boundary changed'}
foreach($s in @('private void RestartToFoyerInternal(bool skipRewardAckWait)', 'private void HandleRestartFoyerPacket(byte[] packet, PeerHandle from)', 'private void InvokeNativeCoopRestart(FloorDescriptor destination)', 'private void InstallFoyerGateHooks(Harmony harmony)', 'public static bool FoyerPartyDoorPrefix(FoyerGungeonDoor __instance)', 'public static void FoyerCharacterHintPrefix(ref bool value)', 'return DeferExitForRewardAcks(toFoyer: true);', 'return hosting && !IsClient && sessionStarted && gm != null && !gm.IsLoadingLevel;', 'return !sessionStarted && GameManager.HasInstance && GameManager.Instance.IsFoyer;', 'RetireFoyerRecovery();', 'gm.TargetQuickRestartLevel = oldTarget;')){if(!$g.Contains($s)){throw "missing production port: $s"}}
$auth=[regex]::Match($g,'(?s)bool FoyerRestartCoordinator\.IPort\.Authorized\(byte\[\] packet, PeerHandle from\)\s*\{[^}]*\}')
if(!$auth.Success){throw 'no production authorization member'}
$stub=@'
namespace UnityEngine { internal class Stub {} }
namespace EtgMultiplayer {
internal struct PeerHandle { internal int id; }
internal sealed class TestPort : FoyerRestartCoordinator.IPort {
 public bool CanStart {get;set;} public bool Deferred, ReturningValue, Ready, StartedValue, Existing, IsClient, HasManualPeer;
 public bool DeferExit(){return Deferred;} public bool HasParadox{get{return true;}}
 public uint Epoch{get{return 0x11223344u;}} public float Now{get;set;}
 public int sent,entered, retired, cleared, applied, ticks, recovered, ended;
 public byte[] last; public byte[] Build(byte tag){var a=new byte[16];a[0]=tag;return a;}
 public void Broadcast(byte[] packet){sent++;last=packet;} public void EndAckWait(){ended++;} public void Enter(){entered++;}
 public bool Returning{get{return ReturningValue;}} public const int PacketSize=16; public byte mySlot=1;
 public PeerHandle manualPeer=new PeerHandle{id=2}; __AUTH__
 public bool ExistingFoyer{get{return Existing;}} public bool Started{get{return StartedValue;}} public bool ReadyToEnter{get{return Ready;}}
 public void ClearGate(){cleared++;} public void Log(string s){} public void RetireRecovery(){retired++;}
 public void ApplyParadox(){applied++;} public void TickGunslinger(){ticks++;} public void TickRecovery(){recovered++;}
}
public static class W1704 {
 static int n;
 static void Check(bool b,string why){n++;if(!b)throw new Exception(why);}
 public static int Run(){
 var s=new FoyerRestartCoordinator.State();var other=new FoyerRestartCoordinator.State();var p=new TestPort();
 Check(!object.ReferenceEquals(s.restartFlags,other.restartFlags),"cross-instance flags");p.Deferred=true;
 FoyerRestartCoordinator.Request(s,p,false);Check(p.sent==0,"non-host");
 p.CanStart=true;FoyerRestartCoordinator.Request(s,p,false);Check(p.sent==0 && s.foyerRestartSequence==0,"reward ACK");
 s.foyerRestartSequence=255;FoyerRestartCoordinator.Request(s,p,true);
 Check(p.entered==1 && p.sent==1 && p.last[0]==0x83 && p.last[6]==1 && BitConverter.ToUInt32(p.last,8)==p.Epoch,"wire/wrap"); var packet=p.last;
 p.Now=0.499f;FoyerRestartCoordinator.Relay(s,p);Check(p.sent==1,"early retry");
 for(int i=1;i<=4;i++){p.Now=i*0.5f;FoyerRestartCoordinator.Relay(s,p);Check(object.ReferenceEquals(packet,p.last)&&p.sent==i+1,"retry");}
 p.ReturningValue=true;p.Now=2.5f;FoyerRestartCoordinator.Relay(s,p);Check(p.sent==6,"late lobby retry");
 p.ReturningValue=false;FoyerRestartCoordinator.Relay(s,p);Check(s.foyerRestartPacket==null && other.foyerRestartSequence==0,"clear relay and isolation");
 p.HasManualPeer=true;var good=p.manualPeer;var wrong=new PeerHandle{id=3};
 FoyerRestartCoordinator.Receive(other,p,packet,good);p.IsClient=true;
 FoyerRestartCoordinator.Receive(other,p,new byte[4],good);p.mySlot=0;FoyerRestartCoordinator.Receive(other,p,packet,good);
 p.mySlot=1;p.HasManualPeer=false;FoyerRestartCoordinator.Receive(other,p,packet,good);p.HasManualPeer=true;
 FoyerRestartCoordinator.Receive(other,p,packet,wrong);Check(other.appliedFoyerRestartSequence==0 && p.cleared==0,"role/length/slot/host authorization");
 p.StartedValue=true;other.appliedFoyerRestartSequence=255;FoyerRestartCoordinator.Receive(other,p,packet,good);
 Check(other.restartFlags.FoyerRestartPending && p.applied==1,"fresh wrapped sequence");
 foreach(byte seq in new byte[]{1,255,0,129}){packet[6]=seq;FoyerRestartCoordinator.Receive(other,p,packet,good);}
 Check(p.cleared==1 && other.appliedFoyerRestartSequence==1,"duplicate, older sequence, reserved zero and half-range");
 FoyerRestartCoordinator.Tick(other,p);Check(p.entered==1,"loading defer");p.Ready=true;FoyerRestartCoordinator.Tick(other,p);FoyerRestartCoordinator.Tick(other,p);
 Check(p.entered==2 && !other.restartFlags.FoyerRestartPending,"one deferred entry");
 p.StartedValue=false;p.Existing=true;
 foreach(byte seq in new byte[]{2,2,1,3,3}){packet[6]=seq;FoyerRestartCoordinator.Receive(other,p,packet,good);FoyerRestartCoordinator.Tick(other,p);}
 Check(p.retired==2 && p.entered==2 && !other.restartFlags.FoyerRestartPending,"repeated existing foyer acknowledgment without reload");
 other.recoveringIntoFoyer=true;FoyerRestartCoordinator.Tick(other,p);Check(p.recovered==1,"character recovery tick");
 FoyerRestartCoordinator.Reset(other,p);Check(p.ended==1 && !other.recoveringIntoFoyer && other.appliedFoyerRestartSequence==0 && other.foyerRestartRetryAt==-1f && s.foyerRestartSequence==1,"reset isolation");
 return n;
} } }
'@
$stub=$stub.Replace('__AUTH__',$auth.Value)
Add-Type -TypeDefinition ($c+[Environment]::NewLine+$f+[Environment]::NewLine+$stub) -CompilerOptions '/langversion:5','/nowarn:0649'
$count=[EtgMultiplayer.W1704]::Run()
Write-Output "W17-04 PASS: $count runtime assertions; production sender guard, stub scene port, two isolated states."
