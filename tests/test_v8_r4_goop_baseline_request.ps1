#requires -Version 7.0
# Offline C#5: run the real state, Begin admission, watchdog and throttle.
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'test_track_h2_session_audio_goop.ps1')
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
# Historical slices inline state fields in the plugin. Project the actual Core
# and its owner members, and bind all accesses to that same fixture instance.
function Get-V8GoopMembers($index,$part) {
    $path=$index.get_Item("EtgMultiplayerGoop$part.cs")
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    if ($tree.GetRoot().ContainsDiagnostics) { throw $path }
    $tree.GetRoot().Members[0].Members[0].Members
}
function Add-V8GoopProjection($index,$selected,$fields,$refs) {
    foreach ($node in (Get-V8GoopMembers $index State)) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $fields.Add($node) }
    }
    foreach ($node in (Get-V8GoopMembers $index BaselineRequestCore)) { $selected.Add($node.ToString()) }
    [void]$refs.Remove('goopState')
    $selected.Add('private EtgMultiplayerPlugin goopState { get { return this; } }')
}
if ($MyInvocation.InvocationName -eq '.') { return }
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
$index=Get-H2UnitIndex (Join-Path $PSScriptRoot '../src')
$files=@{}
foreach ($name in '','State','BaselineRequestCore','Baseline','DefinitionsSync','Recovery') {
    $file=$index.get_Item("EtgMultiplayerGoop$name.cs")
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file),$opt)
    if ($tree.GetRoot().ContainsDiagnostics) { throw "Invalid C#5: $file" }
    $files[$name]=$tree.GetRoot().Members[0].Members[0].Members
}
$fields=@(foreach ($m in ($files.State + $files.BaselineRequestCore)) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $m.Modifiers.Text -notcontains 'const' -and $m.Modifiers.Text -notcontains 'static') {
        $m.Declaration.Variables.Identifier.ValueText
    }
})
if ($fields.Count -ne 255 -or @($fields -ceq 'baselineRequest').Count -ne 1) { throw "state fields $($fields.Count)" }
$body=($files.Values | ForEach-Object { foreach ($member in $_) { $member.ToString() } }) -join [Environment]::NewLine
$body=$body -creplace '(?m)//.*$',''
if ($body -cmatch '\bgoopBaselineRequested(?:At)?\s*=(?!=)') { throw 'direct baseline request write' }
foreach ($name in 'ResetForFloor','AcceptBegin','PublishCut','RequestPromptly','SettleGap','TryTakeWant','ArmKeepingThrottle') {
    $expected=if ($name -eq 'ArmKeepingThrottle') {3} else {1}
    if ([regex]::Matches($body,"\bgoopState\.$name\(").Count -ne $expected) { throw "wrong command count: $name" }
}
function Method($file,$id) {
    $match=@($files[$file] | Where-Object { $_.Identifier.ValueText -ceq $id })
    if ($match.Count -ne 1) { throw $id }
    $match[0].ToString()
}
$repair=Method Recovery TickGoopRepair
$tail=$repair.Substring($repair.IndexOf('SendResult result = TrySendWorldPacketToPeer('))
$table=$body -cmatch '(?s)if \(clientGoopBaselineId == 0 && clientGoopBaselineParts\.Count > 0\)\s*\{\s*goopState\.ArmKeepingThrottle\(\);\s*RequestGoopReplay\("baseline-begin-missing"\);\s*\}'
if (!$table) { throw 'missing definition gate' }
$onTable=$Matches[0]
$code=@(
@'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
internal sealed partial class EtgMultiplayerGoopState {
    internal long goopRepairBaselineAckWhileBusy,goopBaselineRequestsSuppressed,goopDefinitionAsks,goopReplayRequests,goopGapDetected;
    internal int goopRepairNoProgress,goopRepairSnapshotWait;
    internal bool goopRepairPending,goopSnapshotRequired,goopDefinitionTableNeed,goopBaselineTailPending;
    internal ulong appliedGoopOpPrefix,goopNextExpectedOpId,goopWatermarkThrough;
    internal List<int> goopUnresolvedOpIds=new List<int>(),goopDefinitions=new List<int>();
    internal float goopRepairNextAt;
    internal string goopRepairReason;
    internal Clock goopClock=new Clock();
}
class Clock { internal float AgeSince(uint tick){return 0;} }
static class Time { internal static float unscaledTime; }
static class BraveTime { internal static float ScaledTimeSinceStartup; }
enum GoopWireError {None}
enum SendResult {Sent,BufferConsumed,WouldBlock}
static class GoopWire {
    internal const byte RequestWantDefinitions=4;
    internal static bool ValidateBaselineBegin(byte[] p,int rev,out uint id,out uint tick,out int count,out GoopWireError error) {
        id=p[0]; tick=p[1]; count=p[2]; error=GoopWireError.None; return id!=0;
    }
    internal static ulong ReadUInt64(byte[] p,int at){return at==16?1UL:0UL;}
    internal static uint ReadUInt32(byte[] p,int at){return 0;}
    internal static byte[] BuildRequest(ushort f,uint cut,byte want,int rev){return null;}
}
class Probe {
    readonly EtgMultiplayerGoopState goopState=new EtgMultiplayerGoopState();
    const int ProtocolRevision=255,myFloor=1,manualPeer=0;
    bool IsClient=true,sessionStarted=true;
    int sessionEpoch=1,GoopInstallQueued,goopBaselineInstallStallLogged,clientGoopBaselineChunks,clientGoopBaselineFloor;
    int goopBaselineShapeRejects,goopBaselineStaleDrops,goopBaselineRepeatsIgnored,goopBaselineBackpressureRejects,goopBaselineAssemblyTimeouts;
    uint clientGoopBaselineId,clientGoopBaselineNewestId,clientGoopBaselineBeginTick,clientGoopBaselineSnapshotTick,clientGoopBaselineDecodedCells;
    uint clientGoopBaselineReceivedCells,goopBaselineKeepForId,clientGoopBaselineHash;
    ulong clientGoopBaselineOpCut,clientGoopBaselineDefinitionHash;
    float clientGoopBaselineSampleAt,clientGoopBaselineExtraAge,clientGoopBaselineAt,goopBaselineProgressAt;
    byte clientGoopBaselinePhase;
    object goopBaselineKeep;
    List<uint> clientGoopBaselineParts=new List<uint>(),clientGoopBaselineVerifiedIds=new List<uint>();
    void GoopBaselineReleaseClaim(){} void ClearPendingGoopBaselineRefusal(){} void ClearGoopChunkInboundQueue(){}
    void ResetGoopBaselineInstallLedger(){} void LogBoth(string s){}
    ulong GoopDefinitionTableFingerprint(){return 1;}
    string last; void RequestGoopReplay(string s){last=s;}
    uint GoopCut(){return 0;}
    SendResult next;
    SendResult TrySendWorldPacketToPeer(byte[] b,int peer){return next;}
    static int checks;
    static void Check(bool ok,string test){checks++;if(!ok)throw new Exception(test);}
'@
    foreach ($m in ($files[''] + $files.Baseline)) {
        if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $m.Declaration.Variables.Identifier.ValueText -cmatch '^GoopBaseline(RepeatSeconds|AssemblyTtlSeconds|Phase\w+|InstallCellsPerFrame)$') { $m.ToString() }
    }
    Method Recovery GoopBaselineWantAllowed
    Method Recovery RequestGoopBaseline
    Method Recovery GoopRepairSettled
    Method Baseline HandleGoopBaselineBegin
    Method Baseline TickGoopBaselineWatchdog
    "void OnTable() { $onTable }"
    "void Tail(float now,byte want) { $tail"
@'
    void Test(){
        var s=goopState;
        var other=new Probe().goopState;
        Check(!s.goopBaselineRequested && s.goopBaselineRequestedAt==-1000f,"initial");
        RequestGoopBaseline("initial");
        Check(s.goopBaselineRequested && GoopBaselineWantAllowed(0),"prompt");
        Check(!other.goopBaselineRequested && other.goopBaselineRequestedAt==-1000f,"independent");
        s.RequestPromptly();
        Check(!GoopBaselineWantAllowed(1.4999999f) && s.goopBaselineRequestedAt==0,"repeat before");
        Check(GoopBaselineWantAllowed(1.5f) && s.goopBaselineRequestedAt==1.5f,"repeat equal");
        clientGoopBaselineId=1;
        foreach(byte phase in new byte[]{GoopBaselinePhaseInstalling,GoopBaselinePhaseCommitting}){
            clientGoopBaselinePhase=phase;
            Check(!GoopBaselineWantAllowed(5),"busy");
        }
        Check(s.goopRepairBaselineAckWhileBusy==2 && s.goopBaselineRequestsSuppressed==1 && s.goopBaselineRequestedAt==1.5f,"accounting");
        GoopRepairSettled(); Check(s.goopBaselineRequested,"in flight");
        clientGoopBaselineId=0; GoopRepairSettled(); Check(!s.goopBaselineRequested,"settled");
        s.goopSnapshotRequired=true; GoopRepairSettled(); Check(s.goopBaselineRequested,"gap");
        s.PublishCut(); Check(!s.goopBaselineRequested && s.goopBaselineRequestedAt==1.5f,"cut");
        HandleGoopBaselineBegin(new byte[]{1,1,1});
        Check(last=="baseline-table" && !s.goopBaselineRequested,"no table");
        OnTable();Check(!s.goopBaselineRequested,"no parts");
        clientGoopBaselineParts.Add(1);OnTable();
        Check(last=="baseline-begin-missing" && s.goopBaselineRequested && !GoopBaselineWantAllowed(2),"parts keep throttle");
        s.goopDefinitions.Add(1); GoopInstallQueued=GoopBaselineInstallCellsPerFrame*8+1;
        HandleGoopBaselineBegin(new byte[]{0,1,1});Check(s.goopBaselineRequested && clientGoopBaselineId==0,"reject");
        HandleGoopBaselineBegin(new byte[]{1,1,1});
        Check(clientGoopBaselineId==1 && !s.goopBaselineRequested && s.goopBaselineRequestedAt==1.5f,"requested bypass");
        HandleGoopBaselineBegin(new byte[]{2,1,1});Check(goopBaselineBackpressureRejects==1 && clientGoopBaselineId==1,"unsolicited");
        Time.unscaledTime=2.9999998f; TickGoopBaselineWatchdog();Check(!s.goopBaselineRequested,"before ttl");
        Time.unscaledTime=3; TickGoopBaselineWatchdog();TickGoopBaselineWatchdog();
        Check(s.goopBaselineRequested && goopBaselineAssemblyTimeouts==1 && s.goopBaselineRequestedAt==-1000f,"equal ttl");
        Check(GoopBaselineWantAllowed(3),"prompt reset");
        HandleGoopBaselineBegin(new byte[]{1,1,1});HandleGoopBaselineBegin(new byte[]{1,2,1});
        Check(s.goopBaselineRequested && goopBaselineProgressAt==0 && s.goopBaselineRequestedAt==3,"duplicate and shape");
        HandleGoopBaselineBegin(new byte[]{2,1,0});
        Check(!s.goopBaselineRequested && clientGoopBaselineId==2 && goopBaselineProgressAt==3,"replacement");
        Time.unscaledTime=6; TickGoopBaselineWatchdog();Check(s.goopBaselineRequested && goopBaselineAssemblyTimeouts==2,"end");
        s.TryTakeWant(6,1.5f); s.ResetForFloor();Check(!s.goopBaselineRequested && s.goopBaselineRequestedAt==-1000f,"floor");
        s.goopBaselineTailPending=true; s.goopDefinitionAsks=1; next=SendResult.WouldBlock; Tail(6,4);
        Check(s.goopRepairPending && s.goopDefinitionTableNeed && s.goopDefinitionAsks==0 && s.goopBaselineTailPending,"tail blocked");
        foreach(SendResult r in new SendResult[]{SendResult.Sent,SendResult.BufferConsumed}){
            next=r;Tail(6,0);Check(!s.goopRepairPending && s.goopBaselineTailPending && s.goopRepairNextAt==7.5f,"tail accepted");
        }
    }
    public static int Main(){
        new Probe().Test();Console.WriteLine("V8-R4 checks={0} failures=0 stateFields=255 writes=0 C#5/CoreCLR",checks);return 0;
    }
} }
'@
) -join [Environment]::NewLine
Invoke-H2Fixture V8R4 $code @($index.get_Item('EtgMultiplayerGoopBaselineRequestCore.cs'))
