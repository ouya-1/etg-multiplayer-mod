param([ValidateSet('None','WrongFloor','CutEquality','NoRetry','SnapshotCut')][string]$NegativeControl = 'None')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$base = Join-Path $root 'src/Gameplay/ItemsAndOther/Goop'
$flow = [IO.File]::ReadAllText((Join-Path $base 'EtgMultiplayerGoopRecovery.cs'))
$apply = [IO.File]::ReadAllText((Join-Path $base 'EtgMultiplayerGoopReplayApply.cs'))
$repair = [IO.File]::ReadAllText((Join-Path $base 'EtgMultiplayerGoopRepairWatermarkCore.cs'))
$wire = [IO.File]::ReadAllText((Get-ChildItem "$root/src" -Recurse -Filter EtgMultiplayerGoopWire.cs).FullName)
if ($flow -match 'partial\s+class\s+EtgMultiplayerPlugin' -or $flow -notmatch 'internal static class GoopRecoveryFlow') { throw 'Wrong recovery owner' }
# Mutations are in-memory only; each must fail its intended behavioral assertion.
$mutations = @{
    WrongFloor = @('floor != port.myFloor || ', '')
    CutEquality = @('!stamped && opId <= port.State.Capture.CutApplied', '!stamped && opId < port.State.Capture.CutApplied')
    NoRetry = @('if (asked < Port.GoopRepairAskPerIdCap)', 'if (asked == Port.GoopRepairAskPerIdCap)')
    SnapshotCut = @('Math.Min(port.State.Capture.AppliedGoopOpPrefix, uint.MaxValue)', 'Math.Min(port.State.Capture.CutApplied, uint.MaxValue)')
}
if ($NegativeControl -ne 'None') {
    $pair=$mutations[$NegativeControl]; if ([regex]::Matches($flow,[regex]::Escape($pair[0])).Count -ne 1) { throw "Nonunique negative control: $NegativeControl" }
    $flow=$flow.Replace($pair[0],$pair[1])
}
$port = [regex]::Match($apply,'(?ms)^        internal struct GoopRecoveryPort\b.*?^        \}').Value
if (!$port -or ([regex]::Matches($apply,'GoopRecoveryFlow\.\w+\(new GoopRecoveryPort\(this\)')).Count -ne 18) { throw 'Missing port/forwarder' }
$wireParts = foreach ($name in 'BuildRequest','TryReadRequest','ValidateRequest','ValidateRequestRange','WriteMagic','ReadUInt16','WriteUInt16','ReadUInt32','WriteUInt32') {
    $m=[regex]::Matches($wire, "(?ms)^        (?:public|internal|private) static [^\r\n ]+ $name\((?:(?!^        \}).)*?^        \}")
    if ($m.Count -ne 1) { throw "Missing/duplicate wire member: $name" }; $m[0].Value
}
$constants=foreach($name in 'RequestSize','RequestWantReplay','RequestWantBaseline','RequestWantDefinitions','MsgGoopRequest'){
    $m=[regex]::Match($wire,"public const \w+ $name = [^;]+;"); if(!$m.Success){throw $name}; $m.Value
}
$errors=[regex]::Match($wire,'(?ms)^    public enum GoopWireError : byte.*?^ {4}\}').Value
$fixture=@'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
public enum SendResult { Sent, BufferConsumed, WouldBlock }
internal class Capture {
 internal bool SnapshotRequired, DefinitionTableNeed, DeferredPrompt;
 internal ulong CutApplied, AppliedGoopOpPrefix; internal int RepairStalls; internal uint RestoredBurnId;
 internal void RequireDefinitions(){DefinitionTableNeed=true;} internal void ClearDefinitionNeed(){DefinitionTableNeed=false;}
 internal void RequireSnapshot(){SnapshotRequired=true;} internal void CompleteSnapshot(){SnapshotRequired=false;}
 internal void ClearDeferredPrompt(){DeferredPrompt=false;} internal void InstallBaselineCut(ulong n){CutApplied=AppliedGoopOpPrefix=n;}
 internal void ObserveRepair(bool stalled){RepairStalls=stalled?RepairStalls+1:0;}
}
internal struct Burn { internal ulong burnOpId; }
internal struct Op { internal ulong opId; } internal struct Pending { internal Op op; }
internal class EtgMultiplayerGoopState {
 internal readonly GoopRepairWatermarkCore Repair=new GoopRepairWatermarkCore();
 internal readonly Capture Capture=new Capture(); internal List<int> Causality=new List<int>(),goopTransformOwners=new List<int>(), goopDefinitions=new List<int>();
 internal List<ulong> goopUnresolvedOpIds=new List<ulong>(), appliedGoopOpIds=new List<ulong>();internal Queue<ulong> appliedGoopOpOrder=new Queue<ulong>();
 internal Dictionary<ulong,byte> goopUnresolvedAsks=new Dictionary<ulong,byte>();
 internal Queue<Pending> pendingGoopOps=new Queue<Pending>();internal Dictionary<int,Burn> goopCellBurns=new Dictionary<int,Burn>(),goopRestoredBurns=new Dictionary<int,Burn>();
 internal int goopRepairResidualFloor; internal bool goopBaselineRequested;
 internal long goopBaselineRequestsSuppressed,goopDefinitionAsks,goopDefinitionNeedEpisodes,goopExpiredReplaySettled,goopGapDetected,goopNextExpectedOpId,goopRepairAskCapped,goopRepairAskMax,goopRepairBaselineAckWhileBusy,goopRepairEscalations,goopRepairResidualCut,goopRepairResidualEpoch,goopRepairResidualExpected,goopRepairResidualFloorEnds,goopRepairResidualUnresolved,goopRepairResidualWire,goopRepairStallEvents,goopRepairStallToAskMaxMs,goopRepairWaits,goopReplayRequests;
 internal void ArmKeepingThrottle(){goopBaselineRequested=true;} internal void PublishCut(){} internal void RequestPromptly(){goopBaselineRequested=true;}
 internal void SettleGap(bool s){goopBaselineRequested=s;} internal bool ObserveRepairSignature(ulong l,uint c){return true;}
 private float next=-100; internal bool TryTakeWant(float now,float repeat){if(now<next)return false;next=now+repeat;return true;}
}
internal class GameManager {internal static GameManager Instance; internal bool IsLoadingLevel;}
internal static class Time {internal static float unscaledTime;}
internal partial class EtgMultiplayerPlugin : GoopRepairWatermarkCore.IPublisher {
 internal readonly EtgMultiplayerGoopState goopState=new EtgMultiplayerGoopState();
 internal bool IsClient=true,sessionStarted=true,pendingStartSeen;internal int myFloor=2,hostFloorCounter=2;
 internal object currentFloorDescriptor=new object(),clientLoadingFloor,manualPeer;internal float followLoadTimer=-1;
 internal uint sessionEpoch=1,clientGoopBaselineId,goopDigestSum,goopDigestRawSum;internal byte clientGoopBaselinePhase;
 internal long goopBaselineShapeRejects,goopDigestCells,goopDigestManagers,goopDigestRawCells;internal int goopDigestSampleCount;internal Guid wireSessionId;
 internal const byte ProtocolRevision=1,GoopBaselinePhaseInstalling=3,GoopBaselinePhaseCommitting=4,GoopBaselinePhaseIdle=0;
 internal const int GoopRepairAskPerIdCap=2,GoopRepairStallLimit=3,GoopUnresolvedCapacity=512;
 internal const float GoopBaselineRepeatSeconds=1.5f;
 internal int Sends; internal byte[] Last; internal void SendWorldPacket(byte[] p,object peer){Last=p;Sends++;}
 internal SendResult TrySendWorldPacketToPeer(byte[] p,object peer){SendWorldPacket(p,peer);return SendResult.Sent;}
 internal void ResetGoopFloods(){} internal void TickGoopBaselineWatchdog(){} internal string DescribeGoopCellDigest(){return "";}internal void LogBoth(string m){}
 public byte[] CreateWatermarkPacket(){return new byte[14];} public void PublishWatermark(byte[] p){Sends++;}
PORT
}
public static class W16GoopChecks {
 static int n; static void Check(bool p,string name){if(!p)throw new Exception(name);n++;}
 public static int Run(){
 var a=new EtgMultiplayerPlugin(); var p=new EtgMultiplayerPlugin.GoopRecoveryPort(a);var s=a.goopState;Time.unscaledTime=10;
 GoopRecoveryFlow.HandleGoopWatermark(p,GoopWire.BuildRequest(3,27,1,1));Check(s.Repair.Through==0&&a.Sends==0,"foreign floor");
 GoopRecoveryFlow.HandleGoopWatermark(p,GoopWire.BuildRequest(2,27,1,2));Check(s.Repair.Through==0,"revision");
 GoopRecoveryFlow.HandleGoopWatermark(p,GoopWire.BuildRequest(2,27,2,1));Check(s.Repair.Through==0,"not replay watermark");
 GoopRecoveryFlow.HandleGoopWatermark(p,GoopWire.BuildRequest(2,27,1,1));Check(s.Repair.Through==27&&s.Repair.TailPending,"tail");
 GoopRecoveryFlow.HandleGoopWatermark(p,GoopWire.BuildRequest(2,26,1,1));Check(s.Repair.Through==27,"older");
 GoopRecoveryFlow.TickGoopRequest(p);Check(a.Last[12]==5&&a.Sends==1,"empty definition table");
 GoopRecoveryFlow.TickGoopRequest(p);Check(a.Sends==1,"floor request once");
 s.Capture.CutApplied=14;GoopRecoveryFlow.NoteGoopUnresolved(p,13,false);GoopRecoveryFlow.NoteGoopUnresolved(p,14,false);
 Check(s.goopUnresolvedAsks.Count==0,"below/equal without stamp");
 GoopRecoveryFlow.NoteGoopUnresolved(p,11,true);GoopRecoveryFlow.NoteGoopUnresolved(p,17,false);GoopRecoveryFlow.NoteGoopUnresolved(p,17,false);
 Check(s.goopUnresolvedAsks.Count==2&&GoopRecoveryFlow.GoopCut(p)==10,"stamped hole and duplicate");
 GoopRecoveryFlow.SettleGoopOp(p,11);GoopRecoveryFlow.SettleGoopOp(p,11);Check(s.goopExpiredReplaySettled==1&&GoopRecoveryFlow.GoopCut(p)==16,"settle once");
 Time.unscaledTime=12;GoopRecoveryFlow.TickGoopRepair(p);Check(s.goopUnresolvedAsks[17]==1,"first ask");
 Time.unscaledTime=12.1f;GoopRecoveryFlow.TickGoopRepair(p);Check(s.goopUnresolvedAsks[17]==1,"paced retry");
 Time.unscaledTime=12.5f;GoopRecoveryFlow.TickGoopRepair(p);Check(s.goopUnresolvedAsks[17]==2,"second ask");
 Time.unscaledTime=13;GoopRecoveryFlow.TickGoopRepair(p);Check(s.goopUnresolvedAsks[17]==2&&(a.Last[12]&2)!=0,"cap escalates");
 s.Capture.SnapshotRequired=true;s.Capture.AppliedGoopOpPrefix=3;Check(GoopRecoveryFlow.GoopCut(p)==3,"snapshot uses proven prefix");
 int sends=a.Sends;a.myFloor=0;Time.unscaledTime=20;GoopRecoveryFlow.TickGoopRepair(p);Check(a.Sends==sends,"no floor no send");
 a.myFloor=2;GoopRecoveryFlow.TickGoopRepair(p);Check(a.Sends==sends+1&&a.Last[12]==2,"snapshot requests only baseline");
 var b=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin.GoopRecoveryPort(b);
 for(ulong i=1;i<=512;++i)GoopRecoveryFlow.NoteGoopUnresolved(q,i,true);
 GoopRecoveryFlow.NoteGoopUnresolved(q,1,true);Check(!b.goopState.Capture.SnapshotRequired,"duplicate in full table");
 GoopRecoveryFlow.NoteGoopUnresolved(q,513,true);Check(b.goopState.Capture.SnapshotRequired&&b.goopState.goopUnresolvedAsks.Count==512,"capacity requests snapshot");
 return n;}}
}
'@
$types = $fixture.Replace('PORT',$port)
$flowBody=$flow.Substring($flow.IndexOf('namespace EtgMultiplayer'))
$repairBody=$repair.Substring($repair.IndexOf('namespace EtgMultiplayer'))
$all="using Port = EtgMultiplayer.EtgMultiplayerPlugin.GoopRecoveryPort;"+[Environment]::NewLine+$types+[Environment]::NewLine+$flowBody+[Environment]::NewLine+$repairBody+[Environment]::NewLine+"namespace EtgMultiplayer { $errors public static class GoopWire { "+($constants -join [Environment]::NewLine)+[Environment]::NewLine+($wireParts -join [Environment]::NewLine)+" } }"
Add-Type -TypeDefinition $all -CompilerOptions '/langversion:5','/nowarn:0649' -ErrorAction Stop
Write-Output ("W16-08 PASS: {0} checks" -f [EtgMultiplayer.W16GoopChecks]::Run())
